// 실행: node features/clip-markdown/pdf.test.mjs
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';

// pdf.js 일반 빌드는 최신 브라우저용이라 Node에 없는 것만 채운다
globalThis.DOMMatrix ??= class {};
globalThis.Path2D ??= class {};
Uint8Array.prototype.toHex ??= function () { return Buffer.from(this).toString('hex'); };
Map.prototype.getOrInsert ??= function (k, v) { if (!this.has(k)) this.set(k, v); return this.get(k); };
Map.prototype.getOrInsertComputed ??= function (k, f) { if (!this.has(k)) this.set(k, f(k)); return this.get(k); };
const { pageText, pdfToMarkdown } = await import('./pdf.js');

// 줄 → 문단: 간격이 넓거나 다음 단(위로 되돌아감)이면 새 문단, 줄 끝에서 나뉜 단어는 붙인다
const it = (str, y, hasEOL = true) => ({ str, transform: [1, 0, 0, 1, 0, y], height: str ? 10 : 0, hasEOL });
assert.equal(pageText([it('long ', 700, false), it('inter-', 700), it('est rates', 688), it('', 676), it('next', 660), it('column 2', 700)]),
  'long interest rates\n\nnext\n\ncolumn 2');
assert.equal(pageText([it(' ', 700)]), '');

// 글꼴을 넣지 않은 한글 PDF(KSCms-UHC-H): vendor/cmaps가 있어야 읽힌다. C7D1 B1DB = "한글" (CP949)
const text = 'BT /F1 12 Tf 50 700 Td <C7D1B1DB> Tj ET';
const pdf = (stream) => {
  const objs = ['<</Type/Catalog/Pages 2 0 R>>', '<</Type/Pages/Kids[3 0 R]/Count 1>>',
    '<</Type/Page/Parent 2 0 R/MediaBox[0 0 600 800]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>',
    `<</Length ${stream.length}>>stream\n${stream}\nendstream`,
    '<</Type/Font/Subtype/Type0/BaseFont/Batang/Encoding/KSCms-UHC-H/DescendantFonts[6 0 R]>>',
    '<</Type/Font/Subtype/CIDFontType2/BaseFont/Batang/CIDSystemInfo<</Registry(Adobe)/Ordering(Korea1)/Supplement 1>>/FontDescriptor 7 0 R>>',
    '<</Type/FontDescriptor/FontName/Batang/Flags 4/FontBBox[0 0 1000 1000]/ItalicAngle 0/Ascent 800/Descent -200/CapHeight 700/StemV 80>>'];
  let out = '%PDF-1.4\n';
  const offs = objs.map((o, i) => { const at = out.length; out += `${i + 1} 0 obj${o}endobj\n`; return at; });
  const xref = out.length;
  out += `xref\n0 8\n0000000000 65535 f \n${offs.map((o) => `${String(o).padStart(10, '0')} 00000 n \n`).join('')}trailer<</Size 8/Root 1 0 R>>\nstartxref\n${xref}\n%%EOF`;
  return new Uint8Array(Buffer.from(out, 'latin1'));
};
const cmaps = fileURLToPath(new URL('./vendor/cmaps/', import.meta.url)).replaceAll('\\', '/');
assert.equal(await pdfToMarkdown(pdf(text), '제목', cmaps), '# 제목\n\n한글');
assert.equal(await pdfToMarkdown(pdf(''), '스캔본', cmaps), ''); // 글자 없는 PDF
console.log('ok');
