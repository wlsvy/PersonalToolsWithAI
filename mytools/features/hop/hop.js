// 페이지에 주입된다(executeScript files). 화면에 보이는 본문 문장마다 라벨을 띄우고,
// 라벨을 입력하면 그 문장을 선택 상태로 만든다 (nvim hop.nvim 방식).
// 같은 탭에 여러 번 주입되므로 최상위에 const/let을 쓰지 않는다 (재선언 오류).

var HOP_KEYS = 'asdfghjklqweruiopzxcvnm';
var HOP_BLOCKS = 'p, li, blockquote, h1, h2, h3, h4, h5, h6, pre, td, th, dd, dt, figcaption';

// n개의 라벨. 모두 같은 길이라 한 라벨이 다른 라벨의 앞부분이 되지 않는다.
function hopLabels(n) {
  var len = 1;
  while (HOP_KEYS.length ** len < n) len++;
  var out = [];
  for (var i = 0; i < n; i++) {
    var s = '';
    for (var k = 0, x = i; k < len; k++, x = Math.floor(x / HOP_KEYS.length)) s = HOP_KEYS[x % HOP_KEYS.length] + s;
    out.push(s);
  }
  return out;
}

// 문장의 [시작, 끝) 오프셋. 앞뒤 공백은 뺀다.
function sentenceSpans(text) {
  var spans = [];
  for (var seg of new Intl.Segmenter(undefined, { granularity: 'sentence' }).segment(text)) {
    var lead = seg.segment.length - seg.segment.trimStart().length;
    var body = seg.segment.trim();
    if (body) spans.push([seg.index + lead, seg.index + lead + body.length]);
  }
  return spans;
}

// 블록 안의 텍스트 노드들을 이어 붙인 문자열 기준 오프셋 → (노드, 노드 안 오프셋)
function hopRange(nodes, start, end) {
  var range = document.createRange();
  var pos = 0;
  for (var n of nodes) {
    var len = n.data.length;
    if (start >= pos && start <= pos + len) range.setStart(n, start - pos);
    if (end >= pos && end <= pos + len) { range.setEnd(n, end - pos); break; }
    pos += len;
  }
  return range;
}

function hopTargets() {
  var targets = [];
  var vw = innerWidth, vh = innerHeight;
  for (var block of document.querySelectorAll(HOP_BLOCKS)) {
    // 바깥 블록(li 안의 p 등)은 건너뛰고 가장 안쪽 블록만 쓴다
    if (block.querySelector(HOP_BLOCKS)) continue;
    var r = block.getBoundingClientRect();
    if (r.bottom < 0 || r.top > vh || r.width === 0) continue;
    var walker = document.createTreeWalker(block, NodeFilter.SHOW_TEXT);
    var nodes = [];
    while (walker.nextNode()) nodes.push(walker.currentNode);
    var text = nodes.map((n) => n.data).join('');
    for (var [s, e] of sentenceSpans(text)) {
      var range = hopRange(nodes, s, e);
      var rect = range.getClientRects()[0];
      if (rect && rect.top >= 0 && rect.top < vh && rect.left >= 0 && rect.left < vw) targets.push({ range, rect });
    }
  }
  return targets;
}

function hopStart() {
  var targets = hopTargets();
  if (!targets.length) return;
  var labels = hopLabels(targets.length);

  var host = document.createElement('div');
  host.style.cssText = 'position:fixed;inset:0;pointer-events:none;z-index:2147483647';
  var root = host.attachShadow({ mode: 'closed' });
  root.innerHTML = '<style>b{position:fixed;font:bold 11px/1.2 ui-monospace,monospace;padding:0 3px;border-radius:3px;'
    + 'background:#fde047;color:#111;box-shadow:0 1px 3px #0006;text-transform:uppercase}b.dim{display:none}</style>';
  var marks = targets.map((t, i) => {
    var b = document.createElement('b');
    b.textContent = labels[i];
    b.style.left = Math.max(0, t.rect.left - 2) + 'px';
    b.style.top = Math.max(0, t.rect.top - 2) + 'px';
    root.appendChild(b);
    return b;
  });

  // 키는 숨은 입력창으로 받는다. 입력창에 포커스가 있으면 Vimium·사이트 단축키가 키를 가로채지 않는다.
  var input = document.createElement('input');
  input.style.cssText = 'position:fixed;top:0;left:0;width:1px;height:1px;opacity:0;border:0;padding:0';
  document.documentElement.append(host, input);
  input.focus({ preventScroll: true });

  var typed = '';
  var finished = false;
  function done(range) {
    // input.remove()가 blur를 동기로 일으켜 cancel → done이 다시 불린다. 두 번째 remove가 예외를 내서 선택·복사까지 못 가던 문제
    if (finished) return;
    finished = true;
    input.remove();
    host.remove();
    removeEventListener('scroll', cancel, true);
    if (!range) return;
    var sel = getSelection();
    sel.removeAllRanges();
    sel.addRange(range);
    // 페이지 안 복사(execCommand·navigator.clipboard)는 사이트·브라우저에 따라 막혀서,
    // 본문 Markdown 복사와 같은 background → offscreen 경로로 쓴다 (클립보드 기록도 거기서 남긴다).
    chrome.runtime.sendMessage({ type: 'hop-copy', text: range.toString() });
  }
  function cancel() { done(null); }

  input.addEventListener('keydown', (ev) => {
    ev.preventDefault();
    ev.stopPropagation();
    if (ev.key === 'Escape') return cancel();
    if (ev.key === 'Backspace') typed = typed.slice(0, -1);
    // ev.code: 한글 입력 상태여도 물리 키(KeyA 등)로 받는다
    else if (/^Key[A-Z]$/.test(ev.code)) typed += ev.code[3].toLowerCase();
    else return;
    var hit = labels.indexOf(typed);
    if (hit >= 0) return done(targets[hit].range);
    var any = false;
    labels.forEach((l, i) => {
      var on = l.startsWith(typed);
      marks[i].classList.toggle('dim', !on);
      any ||= on;
    });
    if (!any) cancel();
  });
  input.addEventListener('blur', cancel);
  // 스크롤하면 라벨 위치가 어긋나므로 그만둔다
  addEventListener('scroll', cancel, { capture: true, once: true });
}

if (typeof document !== 'undefined') hopStart();
