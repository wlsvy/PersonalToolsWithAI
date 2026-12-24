// Google 번역을 크롬 확장용 주소로 부른다 (키 없음, 비공식이라 Google이 바꾸거나 막을 수 있다).
// rss/desktop/Translator.cs와 같은 방식이다. 단어는 품사별 사전 뜻(dt=bd)도 온다.
const ENDPOINT = 'https://clients5.google.com/translate_a/single?client=dict-chrome-ex&sl=auto&tl=ko&dt=t&dt=bd';
// ponytail: service worker 메모리 캐시라 워커가 잠들면 사라진다. 다시 찾는 게 느려지면 storage.session으로
const cache = new Map();

export async function translate(text) {
  if (cache.has(text)) return cache.get(text);
  // POST: 선택한 문단은 URL 길이를 넘을 수 있다
  const res = await fetch(ENDPOINT, { method: 'POST', body: new URLSearchParams({ q: text }), signal: AbortSignal.timeout(15000) });
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  const out = formatTranslation(await res.json());
  cache.set(text, out);
  return out;
}

// [[["번역","원문",…],…], [["noun",["뜻",…],…],…] | null, …] → 번역문, 그 아래 "noun  뜻 · 뜻 · 뜻" 줄
export function formatTranslation(root) {
  let out = root[0].map((seg) => (typeof seg[0] === 'string' ? seg[0] : '')).join('');
  for (const [pos, means] of Array.isArray(root[1]) ? root[1] : []) out += `\n${pos}  ${means.slice(0, 5).join(' · ')}`;
  return out;
}
