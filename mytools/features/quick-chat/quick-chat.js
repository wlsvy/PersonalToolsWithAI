// content script. Alt+1(Mac은 Option+1): editor의 QuickChat을 페이지 위에 띄운다.
//   질문: 선택한 글(없으면 페이지 본문)에 대해 묻고, 답 아래에서 이어서 묻는다.
//   편집: 입력창·편집 영역에서 선택한 글을 AI 결과로 바꾼다(선택이 없으면 커서 위치에 넣는다). Ctrl+Z로 되돌린다.
// 스니펫은 editor·nvim과 같은 Config/snippets.md를 native host가 읽어 준다. Tab 모드 전환, Enter 실행, Shift+Enter 직접 지시.
// 오버레이는 shadow DOM이 아닌 일반 DOM이다: 키 이벤트의 target이 진짜 <input>이어야 사이트 단축키가 끼어들지 않는다.
// 같은 isolated world의 다른 content script와 이름이 겹치지 않게 전역은 qc로 시작한다.
var qcBox = null;      // 열린 오버레이 상태
var qcSnippets = null; // [{ name, prompt, mode }]: 한 번 읽어 둔다 (스니펫을 고치면 페이지 새로고침)

// q의 글자가 순서대로 name에 들어 있으면 true (대소문자 무시)
function qcFuzzy(q, name) {
  var i = 0;
  name = name.toLowerCase();
  for (var c of q.toLowerCase().replace(/\s+/g, '')) if ((i = name.indexOf(c, i) + 1) === 0) return false;
  return true;
}

// ponytail: {clipboard}는 아직 채우지 않는다 (페이지에서 클립보드를 읽으려면 권한 창이 뜬다)
function qcExpand(template, selection) {
  return selection ? template.replace(/\{selection\}/g, () => selection) : template;
}

// 열기 직전의 대상: 입력창(선택 범위) · 편집 영역(Range) · 일반 선택 글
function qcTarget() {
  var el = document.activeElement;
  if (el instanceof HTMLTextAreaElement || (el instanceof HTMLInputElement && /^(text|search|url|email)$/.test(el.type))) {
    return { el, start: el.selectionStart, end: el.selectionEnd, text: el.value.slice(el.selectionStart, el.selectionEnd), editable: true };
  }
  var sel = getSelection();
  var editable = el?.isContentEditable ? el : null;
  return { el: editable, range: sel.rangeCount ? sel.getRangeAt(0).cloneRange() : null, text: sel.toString(), editable: !!editable };
}

// insertText는 브라우저 실행 취소(Ctrl+Z)에 남는다. 막는 편집기면 입력창만 직접 바꾸고, 그래도 안 되면 false.
function qcApply(t, text) {
  t.el.focus();
  if (t.range) {
    var sel = getSelection();
    sel.removeAllRanges();
    sel.addRange(t.range);
  } else t.el.setSelectionRange(t.start, t.end);
  if (document.execCommand('insertText', false, text)) return true;
  if (t.range) return false;
  t.el.setRangeText(text, t.start, t.end, 'end');
  t.el.dispatchEvent(new Event('input', { bubbles: true }));
  return true;
}

// 페이지 CSS가 끼어들지 않게 all:initial부터 깐 요소
function qcEl(tag, css, parent) {
  var el = document.createElement(tag);
  el.style.cssText = 'all:initial;box-sizing:border-box;display:block;font:14px/1.5 system-ui,sans-serif;color:#222;' + css;
  parent?.append(el);
  return el;
}

async function qcOpen() {
  if (qcBox) return qcBox.input.focus();
  var target = qcTarget();
  var el = qcEl('div', 'position:fixed;top:48px;left:50%;transform:translateX(-50%);width:600px;max-width:calc(100vw - 32px);'
    + 'z-index:2147483647;padding:10px;border:1px solid #ccc;border-radius:10px;background:#fff;box-shadow:0 8px 28px rgba(0,0,0,.25)');
  var head = qcEl('div', 'display:flex;gap:8px;align-items:center;margin-bottom:6px;font-size:12px;color:#666', el);
  var pill = qcEl('span', 'display:inline-block;padding:1px 8px;border-radius:9px;font-size:12px;color:#fff;cursor:pointer', head);
  var hint = qcEl('span', 'display:inline;font-size:12px;color:#666', head);
  var input = qcEl('input', 'width:100%;padding:6px 8px;border:1px solid #bbb;border-radius:6px;background:#fff', el);
  input.placeholder = '스니펫 이름 또는 직접 지시';
  var list = qcEl('div', 'margin-top:6px;max-height:40vh;overflow:auto', el);
  var answer = qcEl('div', 'display:none;margin-top:8px;max-height:50vh;overflow:auto;white-space:pre-wrap;padding:8px;'
    + 'border-radius:6px;background:#f6f6f6', el);
  var foot = qcEl('div', 'display:flex;gap:8px;align-items:center;margin-top:6px;font-size:12px;color:#888', el);
  var keys = qcEl('span', 'display:inline;flex:1;font-size:12px;color:#888', foot);
  var copy = qcEl('button', 'display:none;padding:2px 10px;border:1px solid #bbb;border-radius:6px;background:#fff;font-size:12px;cursor:pointer', foot);
  copy.textContent = '복사';
  document.documentElement.append(el);

  var n = target.text.length;
  hint.textContent = target.editable ? (n ? `입력창 선택 ${n}자` : '입력창 커서 위치') : n ? `선택한 글 ${n}자` : '페이지 본문';
  qcBox = { el, input, list, answer, pill, keys, copy, target, mode: target.editable ? 'edit' : 'ask', rows: [], sel: 0, history: [], result: null, busy: false };
  pill.addEventListener('mousedown', (e) => { e.preventDefault(); qcBox.mode = qcBox.mode === 'ask' ? 'edit' : 'ask'; qcRender(); });
  copy.addEventListener('click', () => chrome.runtime.sendMessage({ type: 'copy-text', text: qcBox.result }).then(() => { copy.textContent = '복사됨'; }));
  input.addEventListener('input', () => { qcBox.sel = 0; qcRender(); });
  input.addEventListener('keydown', qcKey);
  // 사이트 단축키가 bubble 단계에서 받지 않게 (capture 단계 리스너는 보통 입력창이면 무시한다)
  ['keydown', 'keyup', 'keypress'].forEach((t) => input.addEventListener(t, (e) => e.stopPropagation()));
  input.focus();
  qcRender();
  if (!qcSnippets) {
    var res = await chrome.runtime.sendMessage({ type: 'quick-chat-snippets' }).catch(() => null);
    qcSnippets = res?.ok ? res.snippets : [];
    if (qcBox?.el === el) qcRender();
  }
}

function qcRows(q) {
  var rows = (qcSnippets ?? []).filter((s) => qcFuzzy(q, s.name)).map((s) => ({ s }));
  return q ? [...rows, { direct: q }] : rows;
}

function qcRender() {
  var b = qcBox;
  b.pill.textContent = b.mode === 'ask' ? '질문' : '편집';
  b.pill.style.background = b.mode === 'ask' ? '#2563eb' : '#d97706';
  var q = b.input.value.trim();
  b.rows = b.busy ? [] : qcRows(q);
  b.sel = Math.min(b.sel, Math.max(0, b.rows.length - 1));
  b.list.replaceChildren(...b.rows.map((r, i) => {
    var row = qcEl('div', `padding:4px 8px;border-radius:6px;cursor:pointer;${i === b.sel ? 'background:#e8f0fe' : ''}`);
    row.textContent = r.s ? `${r.s.mode === 'edit' ? '[편집]' : r.s.mode === 'ask' ? '[질문]' : ''} ${r.s.name}`.trim() : `직접 지시: ${r.direct}`;
    row.addEventListener('mousedown', (e) => { e.preventDefault(); b.sel = i; qcRun(); });
    return row;
  }));
  if (!qcSnippets) b.list.replaceChildren(Object.assign(qcEl('div', 'padding:4px 8px;color:#888'), { textContent: '스니펫 읽는 중…' }));
  b.keys.textContent = b.history.length
    ? 'Enter 이어서 질문 · Tab 모드 · Esc 닫기'
    : 'Enter 실행 · Shift+Enter 직접 지시 · Tab 모드 · Esc 닫기';
}

function qcKey(e) {
  var b = qcBox;
  if (e.isComposing) return; // 한글 조합 중의 Enter
  if (e.key === 'Escape') return qcClose(true);
  if (e.key === 'Tab') {
    e.preventDefault();
    b.mode = b.mode === 'ask' ? 'edit' : 'ask';
    return qcRender();
  }
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
    e.preventDefault();
    b.sel = (b.sel + (e.key === 'ArrowDown' ? 1 : -1) + b.rows.length) % Math.max(1, b.rows.length);
    return qcRender();
  }
  if (e.key === 'Enter') {
    e.preventDefault();
    if (e.shiftKey) b.sel = b.rows.findIndex((r) => r.direct);
    qcRun();
  }
}

async function qcRun() {
  var b = qcBox;
  var row = b.rows[b.sel];
  if (b.busy || !row) return;
  if (row.s?.mode) b.mode = row.s.mode;
  var instruction = qcExpand(row.s ? row.s.prompt : row.direct, b.target.text);
  var mode = b.mode;
  b.busy = true;
  b.answer.style.display = 'block';
  b.answer.textContent = mode === 'edit' ? '편집 내용 만드는 중…' : '답 만드는 중…';
  b.copy.style.display = 'none';
  qcRender();
  var res = await chrome.runtime.sendMessage({ type: 'quick-chat', mode, instruction, selection: b.target.text, history: b.history })
    .catch((e) => ({ ok: false, error: e.message }));
  if (qcBox !== b) return; // 그 사이 닫았다
  b.busy = false;
  if (!res?.ok) {
    b.answer.textContent = `실패: ${res?.error ?? '응답 없음'}`;
    return qcRender();
  }
  if (mode === 'edit' && b.target.editable) {
    qcClose(false);
    if (qcApply(b.target, res.text)) return;
    // 넣지 못한 편집기(구글 독스 등): 다시 열어 결과를 보여 준다
    qcBox = b;
    document.documentElement.append(b.el);
    b.answer.textContent = '입력창에 넣지 못해 결과만 보여 줍니다.\n\n' + res.text;
  } else {
    b.answer.textContent = res.text;
    if (mode === 'ask') b.history.push({ q: instruction, a: res.text });
  }
  b.result = res.text;
  b.copy.textContent = '복사';
  b.copy.style.display = 'inline-block';
  b.input.value = '';
  b.input.focus();
  qcRender();
}

function qcClose(refocus) {
  if (!qcBox) return;
  var t = qcBox.target;
  qcBox.el.remove();
  qcBox = null;
  if (refocus) t.el?.focus();
}

addEventListener('keydown', (e) => {
  if (e.altKey && !e.ctrlKey && !e.metaKey && e.code === 'Digit1') {
    e.preventDefault();
    e.stopPropagation();
    if (!e.repeat) qcOpen();
  }
}, true);

// 오버레이 밖을 누르면 닫는다
addEventListener('mousedown', (e) => {
  if (qcBox && !qcBox.el.contains(e.target)) qcClose(false);
}, true);
