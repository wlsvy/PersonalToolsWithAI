// content script. Alt+`(Mac은 Option+`): 선택한 글이 있으면 그 번역을, 없으면 포인터 밑 영어 단어의 사전 뜻을
// 포인터 옆 라벨로 띄운다 (rss desk의 t와 같은 기능). 번역은 background가 한다 (페이지 CORS를 피하려고).
// 라벨이 떠 있으면 Ctrl+C(Mac은 Cmd+C)는 라벨 내용을 복사한다.
// 포인터가 단어를 벗어나거나(선택 번역이면 포인터를 움직이거나), 클릭·스크롤·다른 키를 누르면 닫힌다.
// 같은 isolated world의 다른 content script와 이름이 겹치지 않게 전역은 lk로 시작한다.
var lkX = 0, lkY = 0; // 마지막 포인터 위치 (viewport 좌표)
var lkTip = null;     // { el, boxes, word: Range | null, at: [x, y], result }

// text[i]가 속한 영어 단어의 [start, end). 영문자가 아니면 null. 단어 안의 ' ’ -는 이어 본다 (don't, well-known).
function lkWordAt(text, i) {
  var L = (c) => /^[A-Za-z]$/.test(c ?? '');
  var inner = (j) => /^['’-]$/.test(text[j] ?? '') && L(text[j - 1]) && L(text[j + 1]);
  if (!L(text[i])) return null;
  var s = i, e = i + 1;
  while (s > 0 && (L(text[s - 1]) || inner(s - 1))) s--;
  while (e < text.length && (L(text[e]) || inner(e))) e++;
  return [s, e];
}

// 포인터 밑 단어의 Range. 없으면 null.
function lkWordUnder(x, y) {
  var pos = document.caretPositionFromPoint?.(x, y);
  var r = pos ? null : document.caretRangeFromPoint?.(x, y);
  var node = pos ? pos.offsetNode : r?.startContainer, off = pos ? pos.offset : r?.startOffset;
  if (node?.nodeType !== Node.TEXT_NODE) return null;
  // 캐럿은 글자 사이를 가리켜서, 포인터가 단어 마지막 글자의 오른쪽 절반이면 단어 뒤가 된다
  var w = lkWordAt(node.data, off) ?? lkWordAt(node.data, off - 1);
  if (!w) return null;
  var range = document.createRange();
  range.setStart(node, w[0]);
  range.setEnd(node, w[1]);
  // 캐럿은 가장 가까운 글자에 붙으므로 포인터가 실제로 단어 위인지 본다
  var inside = [...range.getClientRects()].some((b) => x >= b.left && x <= b.right && y >= b.top && y <= b.bottom);
  return inside ? range : null;
}

function lkSame(a, b) {
  return a.startContainer === b.startContainer && a.startOffset === b.startOffset && a.endOffset === b.endOffset;
}

async function lkShow() {
  // copiedText: clip-history/capture.js (입력창 선택도 읽는다)
  var text = copiedText(document.activeElement).trim();
  var word = text ? null : lkWordUnder(lkX, lkY);
  lkClose();
  if (word) text = word.toString();
  if (!text) return;
  var el = lkDiv('max-width:460px;padding:6px 10px;border-radius:6px;border:1px solid #ccc;background:#fff;color:#222;'
    + 'font:13px/20px system-ui,sans-serif;white-space:pre-wrap;box-shadow:0 2px 8px rgba(0,0,0,.2)');
  el.textContent = word ? '…' : '번역 중…';
  // 단어는 점선 테두리로 감싼다 (줄바꿈된 단어는 줄마다 하나)
  var boxes = word ? [...word.getClientRects()].map((b) => lkDiv(`left:${b.left - 2}px;top:${b.top}px;width:${b.width + 4}px;`
    + `height:${b.height}px;box-sizing:border-box;border:1px dotted #888;border-radius:2px`)) : [];
  lkTip = { el, boxes, word, at: [lkX, lkY], result: null };
  lkPlace();
  var res = await chrome.runtime.sendMessage({ type: 'lookup', text }).catch((e) => ({ error: e.message }));
  if (lkTip?.el !== el) return; // 그 사이 닫혔거나 다른 라벨이 떴다
  el.textContent = res?.text ?? `(번역 실패: ${res?.error ?? '응답 없음'})`;
  lkTip.result = res?.text ?? null;
  lkPlace();
}

// 페이지 CSS가 끼어들지 않게 all:initial부터 깐 fixed div
function lkDiv(css) {
  var el = document.createElement('div');
  el.style.cssText = 'all:initial;position:fixed;z-index:2147483647;pointer-events:none;' + css;
  document.documentElement.append(el);
  return el;
}

// 포인터 오른쪽 아래. 화면 가장자리면 왼쪽·위로 넘긴다.
function lkPlace() {
  var { el, at: [x, y] } = lkTip, w = el.offsetWidth, h = el.offsetHeight;
  el.style.left = (x + 6 + w > innerWidth ? Math.max(0, x - 6 - w) : x + 6) + 'px';
  el.style.top = (y + 14 + h > innerHeight ? Math.max(0, y - 6 - h) : y + 14) + 'px';
}

function lkClose() {
  if (!lkTip) return;
  lkTip.el.remove();
  lkTip.boxes.forEach((b) => b.remove());
  lkTip = null;
}

addEventListener('mousemove', (e) => {
  lkX = e.clientX;
  lkY = e.clientY;
  if (!lkTip) return;
  if (lkTip.word) {
    var w = lkWordUnder(lkX, lkY);
    if (!w || !lkSame(w, lkTip.word)) lkClose();
  } else if (Math.hypot(lkX - lkTip.at[0], lkY - lkTip.at[1]) > 8) lkClose(); // 몇 px 떨림은 움직임으로 치지 않는다
}, { capture: true, passive: true });

// capture 단계에서 먼저 받아 사이트 단축키보다 앞선다. e.code라 한/영 상태나 Mac의 억양 부호 입력과 상관없다.
addEventListener('keydown', (e) => {
  // 페이지(광고 iframe 포함)가 dispatchEvent로 꾸민 키로 번역·클립보드 복사를 시키지 못하게 한다
  if (!e.isTrusted) return;
  if (e.altKey && !e.ctrlKey && !e.metaKey && e.code === 'Backquote') {
    e.preventDefault();
    e.stopPropagation();
    if (!e.repeat) lkShow();
    return;
  }
  if (!lkTip || ['Control', 'Meta', 'Alt', 'Shift'].includes(e.key)) return;
  if ((e.ctrlKey || e.metaKey) && e.code === 'KeyC' && lkTip.result) {
    e.preventDefault();
    e.stopPropagation();
    chrome.runtime.sendMessage({ type: 'copy-text', text: lkTip.result }).catch(() => {});
    return;
  }
  lkClose();
}, true);

['mousedown', 'scroll', 'blur'].forEach((type) => addEventListener(type, () => lkClose(), { capture: true, passive: true }));
