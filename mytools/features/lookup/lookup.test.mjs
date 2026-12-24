// 실행: node features/lookup/lookup.test.mjs
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
import { formatTranslation } from './translate.js';

// lookup.js는 모듈이 아닌 content script라 vm으로 읽는다 (최상위는 리스너 등록만 한다)
const ctx = { addEventListener() {} };
vm.runInNewContext(readFileSync(new URL('./lookup.js', import.meta.url), 'utf8'), ctx);

const t = "I don't know a well-known café, x-ray.";
const word = (i) => { const w = ctx.lkWordAt(t, i); return w && t.slice(w[0], w[1]); };
assert.equal(word(4), "don't");
assert.equal(word(2), "don't");
assert.equal(word(17), 'well-known');
assert.equal(word(1), null);   // 공백
assert.equal(word(28), 'caf'); // é는 영문자가 아니다
assert.equal(word(34), 'x-ray');
assert.equal(ctx.lkWordAt('-ab', 0), null);

assert.equal(formatTranslation([[['안녕', 'hello'], [null, null, 'annyeong']], [['interjection', ['안녕', '여보세요']]]]), '안녕\ninterjection  안녕 · 여보세요');
assert.equal(formatTranslation([[['첫 문장. ', 'A. '], ['둘째.', 'B.']], null]), '첫 문장. 둘째.');
console.log('ok');
