import { toggleGrayscale } from './features/grayscale/grayscale.js';
import { clipMarkdown, appendMarkdown } from './features/clip-markdown/clip-markdown.js';
import './features/clip-markdown/pdf.js'; // PDF 탭용: globalThis.pdfMarkdown
import { openSummary, openSummaryPanel, fillSummary, stripLinkTitles, stripCitations } from './features/summarize/summarize.js';
import { rememberClip } from './features/clip-history/clip-history.js';
import { boldHighlights } from './features/highlight/bold.js';
import { translate } from './features/lookup/translate.js';

// 우클릭 메뉴 id → 제목, 실행 함수
const MENUS = {
  grayscale: { title: '흑백 전환', run: (tab) => toggleGrayscale(tab.id) },
  clip: {
    title: '본문 Markdown 복사',
    // 탭 우클릭이면 tab은 우클릭한 탭(활성 탭이 아닐 수 있음)
    contexts: ['all', 'tab'],
    run: async (tab) => {
      const md = await clipMarkdown(tab.id);
      // 본문을 못 찾았으면 기존 클립보드를 비우지 않는다
      if (md) await copyText(md);
    },
  },
  'clip-append': {
    title: '본문 Markdown 이어 붙이기',
    run: async (tab) => {
      const md = await clipMarkdown(tab.id);
      if (md) await copyText(md, { append: true });
    },
  },
  'copy-tab-urls': {
    title: '선택한 탭 URL 복사',
    // 'all'에는 탭 표시줄 메뉴('tab')가 포함되지 않는다
    contexts: ['all', 'tab'],
    run: async (tab) => {
      // Cmd/Shift+클릭으로 고른 탭들. 선택 밖의 탭을 우클릭했으면 그 탭만 복사한다
      const tabs = tab?.highlighted === false
        ? [tab]
        : await chrome.tabs.query({ highlighted: true, windowId: tab?.windowId ?? chrome.windows.WINDOW_ID_CURRENT });
      await copyText(tabs.map((t) => t.url).join('\n'));
    },
  },
  'copy-md-link': {
    title: '페이지 Markdown 링크 복사',
    contexts: ['all', 'tab'],
    run: async (tab) => {
      tab ??= (await chrome.tabs.query({ active: true, currentWindow: true }))[0];
      // 단축키 기본값은 manifest 한도(플랫폼당 4개)가 차서 없다. Mac에서 Option+Shift+L을 직접 지정한다.
      await copyText(`[${tab.title.replace(/[\\[\]]/g, '\\$&')}](${tab.url})`);
    },
  },
  hop: {
    title: '문단 골라 선택 (hop)',
    run: async (tab) => {
      tab ??= (await chrome.tabs.query({ active: true, currentWindow: true }))[0];
      await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['features/hop/hop.js'] });
    },
  },
  highlight: {
    title: '핵심 문장 형광펜 켜기·끄기',
    run: async (tab) => {
      tab ??= (await chrome.tabs.query({ active: true, currentWindow: true }))[0];
      await toggleHighlight(tab);
    },
  },
  'highlight-copy': {
    title: '본문 복사 (형광펜 부분 굵게)',
    run: async (tab) => {
      tab ??= (await chrome.tabs.query({ active: true, currentWindow: true }))[0];
      const target = { tabId: tab.id };
      await chrome.scripting.executeScript({ target, files: ['features/highlight/highlight.js'] });
      const [{ result: painted }] = await chrome.scripting.executeScript({ target, func: () => CSS.highlights.has(HL_NAME) });
      const key = `hl:${tab.url}`;
      const { [key]: lines } = await chrome.storage.session.get(key);
      const md = painted && lines ? await clipMarkdown(tab.id) : '';
      if (md) await copyText(boldHighlights(md, lines));
      await chrome.scripting.executeScript({ target, func: (t) => hlToast(t), args: [md ? '본문을 복사했습니다 (형광펜 부분 굵게).' : '칠해진 형광펜이 없습니다.'] });
    },
  },
  summary: { title: '요약·번역 (새 탭)', run: (tab) => openSummary(tab) },
  shortcuts: {
    title: '단축키 목록',
    run: async (tab) => {
      tab ??= (await chrome.tabs.query({ active: true, currentWindow: true }))[0];
      const cmds = (await chrome.commands.getAll()).filter((c) => c.description);
      const rows = [...cmds.map((c) => [c.shortcut || '(지정 안 됨)', c.description]), ...PAGE_KEYS];
      await chrome.scripting.executeScript({ target: { tabId: tab.id }, func: showShortcuts, args: [rows] });
    },
  },
  'summary-panel': {
    title: '요약·번역 (사이드 패널)',
    run: async (tab) => {
      const { key, opened } = openSummaryPanel(tab);
      tab ??= (await chrome.tabs.query({ active: true, currentWindow: true }))[0];
      await Promise.all([opened, fillSummary(key, tab)]);
    },
  },
};

// content script가 페이지에서 직접 받는 키 (chrome.commands가 아니라 브라우저 설정에 안 보인다)
const PAGE_KEYS = [
  ['Alt+`', '라벨 번역 (선택한 글 · 포인터 밑 단어)'],
  ['Ctrl+C', '라벨이 떠 있을 때 라벨 복사'],
  ['Alt+1', 'QuickChat (질문 · 편집)'],
];

// 페이지에 주입된다: 단축키 표를 가운데에 띄우고, 아무 키나 클릭하면 닫는다
function showShortcuts(rows) {
  document.getElementById('mytools-shortcuts')?.remove();
  const el = document.createElement('div');
  el.id = 'mytools-shortcuts';
  el.style.cssText = 'all:initial;position:fixed;top:50%;left:50%;transform:translate(-50%,-50%);z-index:2147483647;'
    + 'padding:14px 18px;border-radius:10px;background:#fff;color:#222;font:13px/1.8 system-ui,sans-serif;box-shadow:0 8px 28px rgba(0,0,0,.3)';
  const mac = /Mac/.test(navigator.platform);
  const key = (k) => (mac ? k.replace('Alt+', 'Option+').replace('Ctrl+C', 'Cmd+C') : k);
  const table = document.createElement('table');
  for (const [k, desc] of rows) {
    const tr = table.insertRow();
    tr.insertCell().textContent = key(k);
    tr.insertCell().textContent = desc;
    tr.cells[0].style.cssText = 'padding-right:16px;font-family:ui-monospace,monospace;white-space:nowrap';
  }
  const note = document.createElement('div');
  note.textContent = '브라우저 단축키 바꾸기: edge://extensions/shortcuts (Chrome은 chrome://)';
  note.style.cssText = 'margin-top:8px;color:#888;font-size:12px';
  el.append(table, note);
  document.documentElement.append(el);
  const close = () => {
    el.remove();
    removeEventListener('keydown', close, true);
    removeEventListener('mousedown', close, true);
  };
  addEventListener('keydown', close, true);
  addEventListener('mousedown', close, true);
}

chrome.runtime.onInstalled.addListener(async () => {
  const keys = await shortcuts();
  for (const [id, { title, contexts = ['all'] }] of Object.entries(MENUS)) {
    chrome.contextMenus.create({ id, title: withKey(title, keys[id]), contexts });
  }
});

// ponytail: 단축키 변경 이벤트가 없어 브라우저 시작 때만 제목을 갱신한다
chrome.runtime.onStartup.addListener(async () => {
  const keys = await shortcuts();
  for (const [id, { title }] of Object.entries(MENUS)) {
    chrome.contextMenus.update(id, { title: withKey(title, keys[id]) });
  }
});

// 명령 id → 사용자가 지정한 실제 단축키 (미지정이면 빈 문자열)
async function shortcuts() {
  const cmds = await chrome.commands.getAll();
  return Object.fromEntries(cmds.map((c) => [c.name, c.shortcut]));
}

const withKey = (title, key) => (key ? `${title}  [${key}]` : title);

// chrome:// 등 주입 불가 페이지에서는 실패하는데, 알릴 UI가 없어 service worker 콘솔에만 남긴다
chrome.contextMenus.onClicked.addListener((info, tab) => {
  MENUS[info.menuItemId]?.run(tab).catch((e) => console.error(info.menuItemId, e));
});

// 단축키(manifest commands) → 같은 id의 메뉴 기능 실행
// Dia는 tab을 넘기지 않으므로(undefined) 각 run이 처리한다
chrome.commands.onCommand.addListener((command, tab) => {
  MENUS[command]?.run(tab).catch((e) => console.error(command, e));
});

// popup [사이드 패널 요약]은 패널을 열면 닫히므로 추출은 여기 맡긴다
chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  if (msg.type === 'summary-panel') fillSummary(msg.key, msg.tab);
  if (msg.type === 'clip-history') rememberClip(msg.text);
  if (msg.type === 'hop-copy' || msg.type === 'copy-text') copyText(msg.text).catch((e) => console.error(msg.type, e));
  // 라벨 번역: content script는 페이지 CORS에 막혀 Google을 직접 못 부른다
  if (msg.type === 'lookup') {
    translate(msg.text).then((text) => sendResponse({ text }), (e) => sendResponse({ error: e.message }));
    return true; // 비동기 응답
  }
  if (msg.type === 'quick-chat' || msg.type === 'quick-chat-snippets') {
    const run = msg.type === 'quick-chat' ? quickChat(msg, sender.tab) : chrome.runtime.sendNativeMessage(HOST, { action: 'snippets' });
    run.then(sendResponse, (e) => sendResponse({ ok: false, error: e.message }));
    return true;
  }
});

// QuickChat(features/quick-chat): 편집은 선택 글만, 질문은 선택 글이 없으면 페이지 본문을 맥락으로 보낸다
async function quickChat({ mode, instruction, selection, history }, tab) {
  const { agent = 'claude' } = await chrome.storage.local.get('agent');
  if (mode === 'edit') return chrome.runtime.sendNativeMessage(HOST, { action: 'edit', target: selection, instruction, agent });
  const markdown = selection || stripCitations(stripLinkTitles(await clipMarkdown(tab.id)));
  if (!markdown) return { ok: false, error: '본문을 찾지 못했습니다. 글을 선택하고 다시 물어보세요.' };
  return chrome.runtime.sendNativeMessage(HOST, {
    action: 'chat', markdown: selection ? markdown : `# ${tab.title}\n\n${markdown}`, history, question: instruction, agent,
  });
}

const HOST = 'com.personaltools.clip';

// 칠해져 있으면 지우고, 아니면 AI가 고른 문장을 칠한다. 고른 문장은 URL별로 storage.session에 둔다(브라우저 닫으면 사라짐).
async function toggleHighlight(tab) {
  const target = { tabId: tab.id };
  const run = async (func, ...args) => (await chrome.scripting.executeScript({ target, func, args }))[0].result;
  await chrome.scripting.executeScript({ target, files: ['features/highlight/highlight.js'] });
  if (await run(() => hlClear())) return;
  // PDF 뷰어 안의 글에는 칠할 수 없으니 AI를 부르기 전에 그만둔다
  if (await run(() => document.contentType === 'application/pdf')) return run((t) => hlToast(t), 'PDF에는 형광펜을 칠할 수 없습니다.');
  const key = `hl:${tab.url}`;
  let { [key]: lines } = await chrome.storage.session.get(key);
  if (!lines) {
    const { agent = 'claude' } = await chrome.storage.local.get('agent');
    const label = { claude: 'Claude', antigravity: 'Antigravity' }[agent] ?? agent;
    await run((t) => hlToast(t, 0), `${label}가 형광펜 칠할 문장을 고르는 중… (보통 10~30초)`);
    const markdown = stripCitations(stripLinkTitles(await clipMarkdown(tab.id)));
    if (!markdown) return run((t) => hlToast(t), '본문을 찾지 못했습니다.');
    let res;
    try {
      res = await chrome.runtime.sendNativeMessage(HOST, { action: 'highlight', markdown: `# ${tab.title}\n\n${markdown}`, agent });
    } catch (e) {
      res = { ok: false, error: e.message };
    }
    if (!res?.ok) return run((t) => hlToast(t, 6000), `형광펜을 칠하지 못했습니다: ${res?.error ?? '응답 없음'}`);
    lines = res.text;
    await chrome.storage.session.set({ [key]: lines });
  }
  const n = await run((l) => hlPaint(l), lines);
  await run((t) => hlToast(t), n ? `형광펜 ${n}곳` : '고른 문장을 페이지에서 찾지 못했습니다.');
}

// service worker에는 navigator.clipboard가 없어 offscreen 문서에서 쓴다
async function copyText(text, { append = false } = {}) {
  await chrome.offscreen.createDocument({
    url: 'offscreen/offscreen.html',
    reasons: ['CLIPBOARD'],
    justification: '추출한 본문을 클립보드에 쓰기(이어 붙일 때는 기존 내용 읽기)',
  });
  try {
    if (append) text = appendMarkdown(await chrome.runtime.sendMessage({ type: 'paste' }), text);
    await chrome.runtime.sendMessage({ type: 'copy', text });
    await rememberClip(text);
  } finally {
    await chrome.offscreen.closeDocument();
  }
}
