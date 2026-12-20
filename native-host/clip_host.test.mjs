// 실행: node native-host/clip_host.test.mjs
import assert from 'node:assert/strict';
import { AGENTS, agyResponse } from './clip_host.mjs';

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

console.log('ok');
