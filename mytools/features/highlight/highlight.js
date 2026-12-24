// 페이지에 주입된다(executeScript files). AI가 본문에서 골라 온 문장(native-host/prompts/highlight.md)을
// 페이지 글에서 찾아 형광펜을 칠한다. CSS Custom Highlight API라 페이지 DOM을 바꾸지 않는다.
// 같은 탭에 여러 번 주입되므로 최상위에 const/let을 쓰지 않는다 (재선언 오류).
// RSS 데스크톱의 rss/desktop/Highlight.cs와 같은 규칙: 공백을 무시하고 정확히 같은 글만 찾는다.

var HL_NAME = 'mytools-hl';

// AI가 Markdown(본문 복사본)에서 옮긴 줄 → 페이지에 보이는 글. 링크·강조·이스케이프 표기와 공백을 뺀다.
function hlKey(line) {
  return line
    .replace(/!\[[^\]]*\]\([^)]*\)/g, '')
    .replace(/\[([^\]]*)\]\([^)]*\)/g, '$1')
    .replace(/\\(.)/g, '$1')
    .replace(/\*\*|__|`|\*/g, '')
    .replace(/^\s*(?:[-•>]|#+|\d+\.)\s+/, '')
    .trim()
    .replace(/^["“]|["”]$/g, '')
    .replace(/\s+/g, '');
}

// 공백을 뺀 글(flat)에서 각 줄이 나오는 [시작, 끝) 위치. 8자 미만 줄은 엉뚱한 곳을 칠해서 건너뛴다.
function hlFind(flat, lines) {
  var found = [];
  for (var line of lines.split('\n')) {
    var key = hlKey(line);
    if (key.length < 8) continue;
    for (var p = flat.indexOf(key); p >= 0; p = flat.indexOf(key, p + key.length)) found.push([p, p + key.length]);
  }
  return found;
}

// 칠한 문장 수를 돌려준다.
function hlPaint(lines) {
  var nodes = [], offs = [], flat = '';
  var walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT, {
    acceptNode: (n) => n.parentElement?.closest('script, style, noscript, textarea, #mytools-hl-toast')
      ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT,
  });
  for (var n = walker.nextNode(); n; n = walker.nextNode()) {
    var t = n.data;
    for (var i = 0; i < t.length; i++) {
      if (/\s/.test(t[i])) continue;
      nodes.push(n);
      offs.push(i);
      flat += t[i];
    }
  }
  var ranges = hlFind(flat, lines).map(([s, e]) => {
    var r = document.createRange();
    r.setStart(nodes[s], offs[s]);
    r.setEnd(nodes[e - 1], offs[e - 1] + 1);
    return r;
  });
  if (!ranges.length) return 0;
  if (!document.getElementById('mytools-hl-style')) {
    var style = document.createElement('style');
    style.id = 'mytools-hl-style';
    style.textContent = `::highlight(${HL_NAME}) { background-color: rgba(255, 200, 46, 0.45); }`;
    document.head.append(style);
  }
  CSS.highlights.set(HL_NAME, new Highlight(...ranges));
  return ranges.length;
}

// 칠해져 있었으면 지우고 true.
function hlClear() {
  var had = CSS.highlights.has(HL_NAME);
  CSS.highlights.delete(HL_NAME);
  return had;
}

// 화면 아래쪽의 짧은 안내. ms가 0이면 다음 안내까지 남는다.
function hlToast(text, ms = 3000) {
  var el = document.getElementById('mytools-hl-toast');
  if (!el) {
    el = document.createElement('div');
    el.id = 'mytools-hl-toast';
    el.style.cssText = 'position:fixed;left:50%;bottom:24px;transform:translateX(-50%);z-index:2147483647;'
      + 'padding:8px 14px;border-radius:8px;background:rgba(30,30,30,.9);color:#fff;font:13px/1.4 system-ui,sans-serif;'
      + 'box-shadow:0 2px 8px rgba(0,0,0,.3);pointer-events:none';
    document.documentElement.append(el);
  }
  el.textContent = text;
  clearTimeout(el.hlTimer);
  if (ms) el.hlTimer = setTimeout(() => el.remove(), ms);
}
