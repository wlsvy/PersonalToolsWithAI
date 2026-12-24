// PDF 뷰어 안의 글은 주입한 스크립트로 읽을 수 없어 파일을 다시 받아 pdf.js로 글자를 뽑는다.
import { getDocument } from './vendor/pdf.min.mjs';
// service worker에서는 Worker를 만들 수 없다. 이 모듈을 불러 두면(globalThis.pdfjsWorker) pdf.js가 같은 스레드에서 돈다.
import './vendor/pdf.worker.min.mjs';

// url이 PDF면 Markdown, 아니면 ''. 글자가 없는 스캔 PDF도 ''.
export async function pdfMarkdown(url, title) {
  const res = await fetch(url, { credentials: 'include' });
  const type = res.headers.get('content-type') ?? '';
  // 서버가 application/octet-stream으로 주는 PDF도 있어 주소도 본다
  if (!res.ok || !(type.includes('pdf') || /\.pdf$/i.test(new URL(url).pathname))) {
    await res.body?.cancel();
    return '';
  }
  return pdfToMarkdown(await res.arrayBuffer(), title);
}
globalThis.pdfMarkdown = pdfMarkdown; // clip-markdown.js가 여기서 찾는다

export async function pdfToMarkdown(data, title, cMapUrl = new URL('./vendor/cmaps/', import.meta.url).href) {
  // cmaps: 글꼴을 넣지 않은 한글 PDF의 글자 코드표 (한국어 것만 넣어 두었다)
  const task = getDocument({ data, cMapUrl, cMapPacked: true, disableFontFace: true, useSystemFonts: false, verbosity: 0 });
  const pdf = await task.promise;
  const pages = [];
  try {
    for (let n = 1; n <= pdf.numPages; n++) {
      const page = await pdf.getPage(n);
      pages.push(pageText((await page.getTextContent()).items));
      page.cleanup();
    }
  } finally {
    await task.destroy();
  }
  const body = pages.filter(Boolean).join('\n\n');
  return body && `# ${title}\n\n${body}`;
}

// 글자 조각들 → 문단. 줄 사이가 글자 높이의 1.6배 넘게 벌어지거나 위로 되돌아가면(다음 단) 새 문단으로 본다.
// ponytail: 표는 줄 단위 글자로만 남는다. 표가 중요해지면 x좌표로 칸을 나눈다.
export function pageText(items) {
  const lines = [];
  let line = null;
  for (const { str, transform, height, hasEOL } of items) {
    if (str) {
      line ??= { text: '', y: transform[5], h: 0 };
      line.text += str;
      line.h = Math.max(line.h, height);
    }
    if (hasEOL && line) {
      lines.push(line);
      line = null;
    }
  }
  if (line) lines.push(line);
  let out = '', prev = null;
  for (const l of lines) {
    const text = l.text.replace(/\s+/g, ' ').trim();
    if (!text) continue;
    const gap = prev && prev.y - l.y;
    if (!prev) out = text;
    else if (gap > 1.6 * Math.max(prev.h, l.h) || gap < -2) out += `\n\n${text}`;
    // 줄 끝에서 나뉜 영어 단어는 붙인다 (inter-\nest → interest)
    else if (/[a-z]-$/.test(out) && /^[a-z]/.test(text)) out = out.slice(0, -1) + text;
    else out += `\n${text}`;
    prev = l;
  }
  return out;
}
