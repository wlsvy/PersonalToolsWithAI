// Chrome Native Messaging 호스트. 확장이 보낸 본문을 claude -p(또는 agy)로 요약·번역하거나 본문에 대한 질문에 답해 돌려준다.
// Chrome이 Dock에서 실행되면 PATH가 /usr/bin:/bin 뿐이라 install.sh(Windows는 install.ps1)가 만든 wrapper가 node 절대 경로로 실행한다.
import { spawnSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { basename, delimiter, dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = dirname(fileURLToPath(import.meta.url));
const IS_WIN = process.platform === 'win32';
// WinGet은 claude.exe를 Links 대신 Packages\<패키지> 폴더에 두고 그 폴더를 사용자 PATH에 더한다.
// 설치 전에 뜬 Chrome은 예전 PATH를 물려주므로 Packages 하위 폴더를 직접 뒤진다.
const WINGET_PACKAGES = IS_WIN && process.env.LOCALAPPDATA && join(process.env.LOCALAPPDATA, 'Microsoft', 'WinGet', 'Packages');
const wingetPackageDirs = () => {
  try {
    return readdirSync(WINGET_PACKAGES).map((d) => join(WINGET_PACKAGES, d));
  } catch {
    return [];
  }
};
const DIRS = [
  ...(process.env.PATH ?? '').split(delimiter),
  ...(IS_WIN
    ? [
        ...wingetPackageDirs(),
        process.env.LOCALAPPDATA && join(process.env.LOCALAPPDATA, 'Microsoft', 'WinGet', 'Links'),
        process.env.APPDATA && join(process.env.APPDATA, 'npm'),
        join(homedir(), '.local', 'bin'),
      ]
    : ['/opt/homebrew/bin', '/usr/local/bin', join(homedir(), '.local', 'bin')]),
].filter(Boolean);
// shortcut: Windows agy 설치 이름(agy.exe/agy.cmd)은 확인하지 못했다. 다르면 여기에 추가한다.
const findBin = (name) => DIRS.flatMap((dir) => (IS_WIN ? [`${name}.exe`, `${name}.cmd`, name] : [name]).map((bin) => join(dir, bin))).find(existsSync);

// 메시지 형식: 4바이트 길이(native byte order — macOS/Windows x64·ARM64는 little-endian) + UTF-8 JSON
async function readMsg() {
  let buf = Buffer.alloc(0);
  for await (const chunk of process.stdin) {
    buf = Buffer.concat([buf, chunk]);
    if (buf.length >= 4 && buf.length >= 4 + buf.readUInt32LE(0)) break;
  }
  if (buf.length < 4) process.exit(0);
  return JSON.parse(buf.subarray(4, 4 + buf.readUInt32LE(0)));
}

function sendMsg(obj) {
  const data = Buffer.from(JSON.stringify(obj));
  const len = Buffer.alloc(4);
  len.writeUInt32LE(data.length);
  process.stdout.write(Buffer.concat([len, data]));
}

// 에이전트별 실행 방법. rss/desktop/Summarizer.cs와 같은 인자를 쓴다.
export const AGENTS = {
  // --tools '': 입력이 신뢰할 수 없는 웹 본문이라 도구를 모두 끈다.
  // --setting-sources '' + --strict-mcp-config: 기본 로그인은 쓰되 전역 CLAUDE.md·플러그인·hook·MCP는 섞지 않는다.
  claude: {
    bin: 'claude',
    args: (prompt) => ['-p', '--model', 'sonnet', '--system-prompt', prompt,
      '--tools', '', '--no-session-persistence', '--setting-sources', '', '--strict-mcp-config'],
    input: (prompt, text) => text,
    output: (stdout) => stdout.trim(),
  },
  // agy에는 시스템 프롬프트·도구 끄기 옵션이 없다. 프롬프트는 메시지 앞에 붙이고, stdin은 stream-json으로만 읽는다.
  // 쓰기·권한 필요 도구는 headless라 자동 거부되지만 파일 읽기는 막지 못한다(docs/features/ai-agent.ai.md).
  antigravity: {
    bin: 'agy',
    args: () => ['--input-format', 'stream-json', '--output-format', 'stream-json', '--model', 'gemini-4-neon-medium',
      '--sandbox', '--disable-slash-commands', '-p='],
    input: (prompt, text) => `${JSON.stringify({ event: 'user', message: { content: `${prompt}\n\n${text}` } })}\n`,
    output: agyResponse,
  },
};

// stream-json 출력의 마지막 result 줄에서 답을 꺼낸다
export function agyResponse(stdout) {
  const line = stdout.split('\n').findLast((l) => l.startsWith('{"event":"result"'));
  if (!line) throw new Error(`agy가 결과를 내지 않았습니다: ${stdout.trim().slice(0, 500)}`);
  const { status, response, error } = JSON.parse(line).result;
  if (status !== 'SUCCESS') throw new Error(`agy: ${error || status}`);
  if (!response?.trim()) throw new Error('agy가 빈 답을 돌려줬습니다.');
  return response.trim();
}

function ask(agentName, prompt, text) {
  const agent = AGENTS[agentName];
  if (!agent) throw new Error(`unknown agent: ${JSON.stringify(agentName)}`);
  const bin = findBin(agent.bin);
  if (!bin) throw new Error(`${agent.bin} CLI를 찾지 못했습니다.`);
  // prompts/examples/<같은 이름>이 있으면 뒤에 붙인다 (사용자가 고친 예시)
  const examples = join(HERE, 'prompts', 'examples', basename(prompt));
  const promptText = readFileSync(join(HERE, 'prompts', prompt), 'utf8')
    + (existsSync(examples) ? `\n\n${readFileSync(examples, 'utf8')}` : '');
  // cwd를 임시 폴더로: 이 저장소의 CLAUDE.md/.claude가 읽히지 않게
  const r = spawnSync(bin, agent.args(promptText),
    { input: agent.input(promptText, text), encoding: 'utf8', maxBuffer: 16 * 1024 * 1024, cwd: tmpdir() });
  if (r.error) throw r.error;
  // agy는 실패해도 result 줄에 이유를 남기므로 종료 코드보다 먼저 읽는다
  if (agent.bin === 'agy' && r.stdout.includes('{"event":"result"')) return agent.output(r.stdout);
  if (r.status !== 0) throw new Error((r.stderr || r.stdout).trim() || `${agent.bin} exit ${r.status}`);
  return agent.output(r.stdout);
}

// prompts/sites/<키워드>.md가 있으면 summary.md 대신 쓴다(오버라이드).
// 호스트 이름을 '.' 단위로 나눠 비교해 www.hankyung.com은 맞고 nothankyung.com은 안 맞게 한다.
export function summaryPrompt(url) {
  let labels;
  try {
    labels = new URL(url).hostname.split('.');
  } catch {
    return 'summary.md';
  }
  const key = readdirSync(join(HERE, 'prompts', 'sites'))
    .map((f) => f.replace(/\.md$/, ''))
    .find((k) => labels.includes(k));
  return key ? join('sites', `${key}.md`) : 'summary.md';
}

// 매 턴 원문·요약·이전 문답을 통째로 보낸다 (세션을 이어가지 않음).
// ponytail: 긴 글·긴 대화면 토큰이 매번 다시 든다. 부담되면 첫 턴 session id로 --resume.
export function chatInput({ markdown, summary = '', history = [], question }) {
  const turns = history.map(({ q, a }) => `<q>${q}</q>\n<a>${a}</a>`).join('\n');
  return `<document>
${markdown}
</document>
<summary>
${summary}
</summary>
<history>
${turns}
</history>
<question>
${question}
</question>`;
}

// 인라인 편집(QuickChat 편집 모드). editor/core/ChatSupport.cs의 BuildEditInput을 줄인 것이다.
export const editInput = ({ target = '', instruction }) => `<target>\n${target}\n</target>\n<instruction>\n${instruction}\n</instruction>`;

// 원문에 없던 바깥 코드 펜스로 감싸 오면 벗긴다
export function unwrapFence(reply, target = '') {
  const m = reply.trim().match(/^```[^\n]*\n([\s\S]*?)\n```$/);
  return m && !target.trimStart().startsWith('```') ? m[1] : reply.trim();
}

// Config/snippets.md(editor·nvim QuickChat과 같은 파일): "## [ask|edit] 이름" 아래가 지시문
export function parseSnippets(md) {
  const out = [];
  for (const part of md.replace(/^\uFEFF/, '').replace(/\r\n/g, '\n').split(/^## /m).slice(1)) {
    const [header, ...body] = part.split('\n');
    const prompt = body.join('\n').trim();
    const [, tag, name] = header.trim().match(/^(?:\[(ask|edit)\]\s*)?(.*)$/i);
    if (name && prompt) out.push({ name, prompt, mode: tag?.toLowerCase() ?? null });
  }
  return out;
}

function handle(msg) {
  if (msg.action === 'snippets') {
    const file = join(HERE, '..', 'Config', 'snippets.md');
    return { ok: true, snippets: existsSync(file) ? parseSnippets(readFileSync(file, 'utf8')) : [] };
  }
  const agent = msg.agent ?? 'claude'; // agent 없이 오는 예전 확장은 Claude
  if (msg.action === 'summary') return { ok: true, text: ask(agent, summaryPrompt(msg.url), msg.markdown) };
  if (msg.action === 'chat') return { ok: true, text: ask(agent, 'chat.md', chatInput(msg)) };
  if (msg.action === 'translate') return { ok: true, text: ask(agent, 'translate.md', msg.markdown) };
  if (msg.action === 'edit') return { ok: true, text: unwrapFence(ask(agent, 'edit.md', editInput(msg)), msg.target) };
  if (msg.action === 'highlight') return { ok: true, text: ask(agent, 'highlight.md', msg.markdown) };
  return { ok: false, error: `unknown action: ${JSON.stringify(msg.action)}` };
}

// import(테스트)할 때는 실행하지 않는다
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    sendMsg(handle(await readMsg()));
  } catch (e) {
    // 확장에 알릴 수 있게 모든 실패를 응답으로 돌려준다
    sendMsg({ ok: false, error: e.message });
  }
}
