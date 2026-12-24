// 실행: node native-host/clip_host.test.mjs
import assert from 'node:assert/strict';
import { AGENTS, agyResponse, parseSnippets, unwrapFence, editInput } from './clip_host.mjs';

// Claude: 프롬프트는 --system-prompt, 본문은 stdin 그대로, 도구는 끈다
const claude = AGENTS.claude;
assert.deepEqual(claude.args('P').slice(0, 5), ['-p', '--model', 'sonnet', '--system-prompt', 'P']);
assert.ok(claude.args('P').includes('--tools'));
assert.equal(claude.input('P', 'body'), 'body');

// Antigravity: 프롬프트 + 본문을 stream-json 한 줄로, -p= 는 붙여 쓴다
const agy = AGENTS.antigravity;
assert.ok(agy.args().includes('--sandbox'));
assert.equal(agy.args().at(-1), '-p=');
const line = agy.input('P', 'body');
assert.ok(line.endsWith('\n'));
assert.deepEqual(JSON.parse(line), { event: 'user', message: { content: 'P\n\nbody' } });

// agy 출력: 마지막 result 줄의 response
const ok = '{"event":"init"}\n{"event":"step_update"}\n{"event":"result","result":{"status":"SUCCESS","response":"답\\n"}}\n';
assert.equal(agyResponse(ok), '답');
assert.throws(() => agyResponse('{"event":"result","result":{"status":"ERROR","response":"","error":"bad"}}'), /agy: bad/);
assert.throws(() => agyResponse('{"event":"result","result":{"status":"SUCCESS","response":""}}'), /빈 답/);
assert.throws(() => agyResponse('error: not logged in'), /결과를 내지 않았습니다/);

// QuickChat 스니펫: BOM·CRLF, [ask]/[edit] 태그, 본문 없는 항목은 뺀다
const snip = parseSnippets('\uFEFF# 제목\r\n\r\n설명\r\n\r\n## [edit] 다듬기\r\n간결하게.\r\n\r\n## [ASK] 설명\r\n"{selection}" 설명\r\n## 빈 항목\r\n\r\n## 태그 없음\r\n그냥');
assert.deepEqual(snip, [
  { name: '다듬기', prompt: '간결하게.', mode: 'edit' },
  { name: '설명', prompt: '"{selection}" 설명', mode: 'ask' },
  { name: '태그 없음', prompt: '그냥', mode: null },
]);
assert.equal(unwrapFence('```text\n고친 글\n```\n'), '고친 글');
assert.equal(unwrapFence('```js\nx\n```', '```js\ny\n```'), '```js\nx\n```');
assert.equal(unwrapFence('  그대로 \n'), '그대로');
assert.ok(editInput({ target: 'A', instruction: 'B' }).includes('<target>\nA\n</target>'));

console.log('ok');
