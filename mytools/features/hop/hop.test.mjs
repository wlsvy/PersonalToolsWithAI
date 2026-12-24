// 실행: node features/hop/hop.test.mjs
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

// hop.js는 모듈이 아니라 주입 스크립트라 vm으로 읽는다 (document가 없으면 실행만 건너뛴다)
const ctx = {};
vm.runInNewContext(readFileSync(new URL('./hop.js', import.meta.url), 'utf8'), ctx);

const one = [...ctx.hopLabels(3)];
assert.deepEqual(one, ['a', 's', 'd']);
const two = ctx.hopLabels(30);
assert.equal(new Set(two).size, 30);
assert.ok(two.every((l) => l.length === 2));

const text = '\n  첫 문장입니다. Second one!  셋째?\n ';
const [s, e] = ctx.paragraphSpan(text);
assert.equal(text.slice(s, e), '첫 문장입니다. Second one!  셋째?');
assert.equal(ctx.paragraphSpan(' \n '), null);
console.log('ok');
