// 본문 Markdown 전문에서 형광펜 문장(AI가 고른 줄)을 찾아 **굵게** 감싼다. 페이지에 칠하는 highlight.js와 같은 규칙:
// 공백을 무시하고 같은 글을 찾는다. Markdown 표기(이스케이프 \, 강조 * _ `, 링크 [](url), 이미지)는 글자로 치지 않는다.
// ponytail: 원문에 이미 있는 **굵게**와 겹치면 표기가 엉킬 수 있다. 문제가 되면 겹치는 구간은 건너뛰게.

// 보이는 글자만 이어 붙인 flat과, flat 글자마다의 Markdown 위치
function visible(md) {
  let flat = '';
  const at = [];
  for (let i = 0; i < md.length; i++) {
    const c = md[i];
    if (c === '!' && md[i + 1] === '[') {
      const end = md.indexOf(')', md.indexOf('](', i));
      if (end > 0) { i = end; continue; }
    }
    if (c === ']' && md[i + 1] === '(') {
      const end = md.indexOf(')', i);
      if (end > 0) { i = end; continue; }
    }
    if (c === '\\' && i + 1 < md.length) { i++; flat += md[i]; at.push(i); continue; }
    if (/\s|[*_`[]/.test(c)) continue;
    flat += c;
    at.push(i);
  }
  return { flat, at };
}

const key = (line) => visible(line.trim().replace(/^(?:[-•>]|#+|\d+\.)\s+/, '').replace(/^["“]|["”]$/g, '')).flat;

export function boldHighlights(md, lines) {
  const { flat, at } = visible(md);
  const ranges = [];
  for (const line of lines.split('\n')) {
    const k = key(line);
    if (k.length < 8) continue;
    for (let p = flat.indexOf(k); p >= 0; p = flat.indexOf(k, p + k.length)) ranges.push([at[p], at[p + k.length - 1] + 1]);
  }
  // 겹치는 구간 합치기 → 빈 줄(문단 경계)에서 나누기 → 뒤에서부터 ** 넣기
  ranges.sort((a, b) => a[0] - b[0]);
  const merged = [];
  for (const r of ranges) {
    if (merged.length && r[0] <= merged.at(-1)[1]) merged.at(-1)[1] = Math.max(merged.at(-1)[1], r[1]);
    else merged.push([...r]);
  }
  const parts = merged.flatMap(([s, e]) => {
    const out = [];
    let from = s;
    for (const m of md.slice(s, e).matchAll(/\n\s*\n/g)) {
      out.push([from, s + m.index]);
      from = s + m.index + m[0].length;
    }
    return [...out, [from, e]];
  });
  let res = md;
  for (const [s, e] of parts.reverse()) {
    let a = s, b = e;
    while (a < b && /\s/.test(res[a])) a++;
    while (b > a && /\s/.test(res[b - 1])) b--;
    if (a < b) res = `${res.slice(0, a)}**${res.slice(a, b)}**${res.slice(b)}`;
  }
  return res;
}
