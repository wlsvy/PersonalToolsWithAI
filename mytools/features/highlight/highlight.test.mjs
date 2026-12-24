// 실행: node features/highlight/highlight.test.mjs
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

// highlight.js는 모듈이 아니라 주입 스크립트라 vm으로 읽는다 (최상위에서 document를 쓰지 않는다)
const ctx = {};
vm.runInNewContext(readFileSync(new URL('./highlight.js', import.meta.url), 'utf8'), ctx);

assert.equal(ctx.hlKey('- **올해** 피해액이 [33억원](https://x.y/a)으로 집계됐다\\.'), '올해피해액이33억원으로집계됐다.');
assert.equal(ctx.hlKey('"고수온 특보 기간도 26일 줄었다."'), '고수온특보기간도26일줄었다.');

const flat = '제목올해피해액이33억원으로집계됐다.뒤문장.고수온특보기간도26일줄었다.';
const lines = '올해 피해액이 33억원으로\n집계됐다.\n올해 피해액이 33억원으로 집계됐다.\n고수온 특보 기간도 26일 줄었다.\n짧음';
const hits = Array.from(ctx.hlFind(flat, lines), ([s, e]) => flat.slice(s, e));
assert.deepEqual([...hits], ['올해피해액이33억원으로', '올해피해액이33억원으로집계됐다.', '고수온특보기간도26일줄었다.']);
console.log('ok');

// boldHighlights: Markdown 전문에서 형광펜 줄을 굵게 (링크·이스케이프 무시, 문단 경계에서 나눔)
const { boldHighlights } = await import('./bold.js');
const md = '# 제목\n\n앞 문장. 올해 [피해액](https://a.b/c)이\n33억원\\.이다. 뒤 문장.\n\n칠 안 된 문단.\n\n첫 문단 끝 구절이다\n\n둘째 문단 시작 구절';
const out = boldHighlights(md, '올해 피해액이 33억원.이다.\n첫 문단 끝 구절이다 둘째 문단 시작 구절\n짧음');
assert.equal(out, '# 제목\n\n앞 문장. **올해 [피해액](https://a.b/c)이\n33억원\\.이다.** 뒤 문장.\n\n칠 안 된 문단.\n\n**첫 문단 끝 구절이다**\n\n**둘째 문단 시작 구절**');
console.log('ok bold');
