const FILES = [
  'features/clip-markdown/vendor/Readability.js',
  'features/clip-markdown/vendor/turndown.js',
  'features/clip-markdown/extract.js',
];

// 현재 탭의 본문을 Markdown(이미지는 ![](url))으로 추출한다. 본문을 못 찾으면 ''.
export async function clipMarkdown(tabId) {
  let md = '', failed;
  try {
    md = await extractPage(tabId);
  } catch (e) {
    failed = e;
  }
  if (md) return md;
  // PDF 뷰어는 스크립트로 읽을 수 없다(빈 결과이거나 주입 실패). 주소가 PDF면 파일에서 뽑는다.
  const { url = '', title } = await chrome.tabs.get(tabId);
  if (/^(https?|file):/.test(url)) {
    // pdf.js(1.7MB)는 popup에서는 필요할 때만 부르고, 동적 import를 못 쓰는 service worker에서는 background.js가 미리 부른다
    if (!globalThis.pdfMarkdown) await import('./pdf.js');
    md = await globalThis.pdfMarkdown(url, title);
  }
  if (!md && failed) throw failed;
  return md;
}

async function extractPage(tabId) {
  // 네이버 블로그처럼 본문이 iframe 안에 있는 페이지가 있어 모든 프레임에서 돌리고 가장 긴 결과를 고른다
  const target = { tabId, allFrames: true };
  await chrome.scripting.executeScript({ target, files: FILES });
  const results = await chrome.scripting.executeScript({ target, func: () => extractMarkdown() });
  return results.map((r) => r.result ?? '').reduce((a, b) => (b.length > a.length ? b : a), '');
}

// 이어 붙이기: 기존 클립보드 내용이 있으면 구분선 뒤에 붙인다
export const appendMarkdown = (prev, md) => (prev.trim() ? `${prev.trimEnd()}\n\n---\n\n${md}` : md);
