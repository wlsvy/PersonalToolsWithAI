// 실행: node features/quick-chat/quick-chat.test.mjs
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

// content script라 vm으로 읽는다 (최상위는 리스너 등록만 한다)
const ctx = { addEventListener() {} };
vm.runInNewContext(readFileSync(new URL('./quick-chat.js', import.meta.url), 'utf8'), ctx);

assert.ok(ctx.qcFuzzy('맞교', '맞춤법 · 띄어쓰기 교정'));
assert.ok(ctx.qcFuzzy('Tr En', '번역 (한 ↔ 영) translate english'));
assert.ok(ctx.qcFuzzy('', '아무거나'));
assert.ok(!ctx.qcFuzzy('교맞', '맞춤법 · 띄어쓰기 교정'));

assert.equal(ctx.qcExpand('"{selection}" 설명, {selection}', 'a$&b'), '"a$&b" 설명, a$&b');
assert.equal(ctx.qcExpand('"{selection}" 설명', ''), '"{selection}" 설명');

ctx.qcSnippets = [{ name: '설명', prompt: 'p', mode: 'ask' }, { name: '다듬기', prompt: 'q', mode: 'edit' }];
assert.deepEqual(ctx.qcRows('').map((r) => r.s.name), ['설명', '다듬기']);
assert.deepEqual(JSON.parse(JSON.stringify(ctx.qcRows('설'))), [{ s: ctx.qcSnippets[0] }, { direct: '설' }]);
console.log('ok');
