-- 대시보드 날씨 블록: [날씨 | 미세먼지 | 달 위상] 픽셀 아이콘을 한 행에 + 상세 텍스트
-- ponytail: wttr.in·Open-Meteo 둘 다 API 키 불필요
local M = {}

-- 위치는 좌표로 고정 (IP 기준 자동 위치는 회사망·통신사 IP 때문에 엉뚱한 곳으로 잡힘)
-- MAIN = 큰 아이콘, OTHERS = 아래 요약 표
local MAIN = { name = '서울', lat = 37.5665, lon = 126.9780 }
local OTHERS = {
    { name = '서울 광진', lat = 37.5385, lon = 127.0823 },
    { name = '서울 강남', lat = 37.5172, lon = 127.0473 },
    { name = '제주 제주시', lat = 33.4996, lon = 126.5312 },
}

local function coords(places)
    local lats = vim.tbl_map(function(p) return p.lat end, places)
    local lons = vim.tbl_map(function(p) return p.lon end, places)
    return table.concat(lats, ','), table.concat(lons, ',')
end

-- 메인은 wttr.in(달 위상·체감온도 포함), 요약 표는 Open-Meteo(여러 지점을 한 번에 조회)
local WEATHER_URL = string.format('wttr.in/%s,%s?format=j2', MAIN.lat, MAIN.lon)
local OTHERS_URL = string.format('https://api.open-meteo.com/v1/forecast?latitude=%s&longitude=%s&current=temperature_2m,weather_code', coords(OTHERS))
-- 미세먼지는 MAIN + OTHERS 전부 한 번에. 응답 1번째 = MAIN
local AIR_URL = string.format('https://air-quality-api.open-meteo.com/v1/air-quality?latitude=%s&longitude=%s&current=pm10,pm2_5',
    coords(vim.list_extend({ MAIN }, OTHERS)))

-- 아이콘 한 변의 픽셀 수. 반 블록(▀)이라 화면에선 N칸 x N/2줄
local N = 20

-- vim.o.background 별 팔레트. light는 밝은 배경에서 보이도록 진하게
local COLORS = {
    dark = {
        WeatherSun = '#f9e2af', WeatherCloud = '#cdd6f4', WeatherRain = '#89b4fa',
        WeatherSnow = '#ffffff', WeatherBolt = '#fab387', WeatherFog = '#9399b2',
        WeatherCold = '#74c7ec', WeatherCool = '#94e2d5', WeatherMild = '#a6e3a1',
        WeatherWarm = '#f9e2af', WeatherHot = '#f38ba8',
        AirGood = '#89b4fa', AirNormal = '#a6e3a1', AirBad = '#fab387', AirWorst = '#f38ba8',
        WeatherMoon = '#f9e2af',
    },
    light = {
        WeatherSun = '#df8e1d', WeatherCloud = '#7c7f93', WeatherRain = '#1e66f5',
        WeatherSnow = '#04a5e5', WeatherBolt = '#fe640b', WeatherFog = '#9ca0b0',
        WeatherCold = '#1e66f5', WeatherCool = '#179299', WeatherMild = '#40a02b',
        WeatherWarm = '#df8e1d', WeatherHot = '#d20f39',
        AirGood = '#1e66f5', AirNormal = '#40a02b', AirBad = '#fe640b', AirWorst = '#d20f39',
        WeatherMoon = '#df8e1d',
    },
}

-- 명암 팔레트: 키 '이름+밝기'(예: Sun12, Cloud4, L7)의 밝기 0~15를 {어두운 끝, 밝은 끝} 사이로 보간
-- L/S = 달의 햇빛 면/그림자 면, Storm = 비·뇌우용 어두운 구름
local SHADES = {
    dark = {
        Sun = { '#e0702a', '#fff6c2' }, Cloud = { '#6c7086', '#f5f7ff' }, Storm = { '#45475a', '#a6adc8' },
        Rain = { '#2f5fc4', '#b4d0ff' }, Snow = { '#8fa4c8', '#ffffff' }, Bolt = { '#e08a00', '#fff27a' },
        Fog = { '#45475a', '#bac2de' },
        L = { '#6e5c2e', '#fff4c8' }, S = { '#232434', '#3a3c4e' },
    },
    light = {
        Sun = { '#b8460c', '#f7c548' }, Cloud = { '#5c5f77', '#b4b8c8' }, Storm = { '#3c3f52', '#8c8fa1' },
        Rain = { '#0b3fb5', '#5b93f7' }, Snow = { '#04729a', '#58c4ec' }, Bolt = { '#c24a00', '#f59e0b' },
        Fog = { '#7c7f93', '#c5c9d4' },
        L = { '#8a5a12', '#f2b544' }, S = { '#c5c9d4', '#e0e3ea' },
    },
}

local function lerp_hex(a, b, t)
    local out = '#'
    for i = 2, 6, 2 do
        local x, y = tonumber(a:sub(i, i + 1), 16), tonumber(b:sub(i, i + 1), 16)
        out = out .. string.format('%02x', math.floor(x + (y - x) * t + 0.5))
    end
    return out
end

local function color_of(key)
    local theme = vim.o.background == 'light' and 'light' or 'dark'
    if COLORS[theme][key] then return COLORS[theme][key] end -- 'AirGood' 같은 단색 키
    local name, level = key:match('^(%a+)(%d+)$')
    local ends = SHADES[theme][name]
    return lerp_hex(ends[1], ends[2], tonumber(level) / 15)
end

-- 0~1 → 'Name0'~'Name15'
local function shade(name, t)
    return name .. math.floor(math.max(0, math.min(1, t)) * 15 + 0.5)
end

-- 반 블록 한 칸 = 위 픽셀(fg) + 아래 픽셀(bg) 조합이라 그룹을 쓰는 대로 만들어 기억해 둠
local pixel_groups = {}

local function set_pixel_group(name, keys)
    vim.api.nvim_set_hl(0, name, { fg = color_of(keys[1]), bg = keys[2] and color_of(keys[2]) or nil })
end

local function pixel_group(top, bottom)
    local name = 'WeatherPx_' .. top .. '_' .. (bottom or '')
    if not pixel_groups[name] then
        pixel_groups[name] = { top, bottom }
        set_pixel_group(name, pixel_groups[name])
    end
    return name
end

local function apply_colors()
    for name, color in pairs(COLORS[vim.o.background] or COLORS.dark) do
        vim.api.nvim_set_hl(0, name, { fg = color })
    end
    for name, keys in pairs(pixel_groups) do
        set_pixel_group(name, keys)
    end
end

-- 테마를 바꾸면(colorscheme 변경 시 하이라이트가 초기화됨) 다시 적용
vim.api.nvim_create_autocmd('ColorScheme', { callback = apply_colors })
vim.api.nvim_create_autocmd('OptionSet', { pattern = 'background', callback = apply_colors })

-- 픽셀 함수 pixel(x, y) → 색 키 또는 nil. x, y는 -1~1 (오른쪽·아래가 +)
-- 반 블록으로 찍어 세그먼트 행 목록 { { {텍스트, 하이라이트}, ... }, ... } 으로 변환
local function draw(pixel)
    local function at(i, j) return pixel((i + 0.5) / N * 2 - 1, (j + 0.5) / N * 2 - 1) end
    local rows = {}
    for r = 0, N / 2 - 1 do
        local segs = { { '' } }
        for i = 0, N - 1 do
            local top, bottom = at(i, 2 * r), at(i, 2 * r + 1)
            local ch, hl = ' ', nil
            if top then
                ch, hl = '▀', pixel_group(top, bottom)
            elseif bottom then
                ch, hl = '▄', pixel_group(bottom)
            end
            local last = segs[#segs]
            if last[2] == hl then last[1] = last[1] .. ch else table.insert(segs, { ch, hl }) end
        end
        table.insert(rows, segs)
    end
    return rows
end

-- 도형 헬퍼
local function in_circle(x, y, cx, cy, r) return (x - cx) ^ 2 + (y - cy) ^ 2 <= r * r end

local function near_segment(x, y, ax, ay, bx, by, w)
    local dx, dy = bx - ax, by - ay
    local t = math.max(0, math.min(1, ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)))
    return (x - ax - t * dx) ^ 2 + (y - ay - t * dy) ^ 2 <= w * w
end

-- 중심 (cx, cy), 배율 s 인 해: 가운데가 밝은 원 + 길고 짧은 빛살이 번갈아
local function sun(x, y, cx, cy, s)
    local px, py = (x - cx) / s, (y - cy) / s
    local r = math.sqrt(px * px + py * py)
    if r <= 0.44 then
        -- 왼쪽 위에서 빛 받는 느낌으로 중심을 살짝 비낌
        local d = math.sqrt((px + 0.12) ^ 2 + (py + 0.12) ^ 2) / 0.56
        return shade('Sun', 1 - d * 0.75)
    end
    local angle = math.atan2(py, px)
    local k = math.floor(angle / (math.pi / 4) + 0.5)
    local reach = (k % 2 == 0) and 0.98 or 0.8
    if r < 0.58 or r > reach then return nil end
    if math.abs(r * math.sin(angle - k * math.pi / 4)) < 0.085 then
        return shade('Sun', 0.75 - (r - 0.58) * 0.9)
    end
end

-- 아래로 dy 만큼 내린 구름 모양: 크기가 다른 원 세 개 + 평평한 바닥
local function cloud_shape(x, y, dy)
    y = y - dy
    return in_circle(x, y, -0.5, 0.2, 0.3) or in_circle(x, y, -0.05, -0.05, 0.45)
        or in_circle(x, y, 0.47, 0.13, 0.33) or (x > -0.62 and x < 0.62 and y > 0.2 and y < 0.48)
end

-- 구름 명암: 위쪽 가장자리는 하이라이트, 아래로 갈수록 어둡고 바닥 테두리는 그늘
local function cloud(x, y, dy, name)
    if not cloud_shape(x, y, dy) then return nil end
    local step = 2 / N
    local t = 1 - (y - dy + 0.5) / 1.0 * 0.55
    if not cloud_shape(x, y - step, dy) then t = 1 end
    if not cloud_shape(x, y + step, dy) then t = t - 0.35 end
    return shade(name or 'Cloud', t)
end

-- 구름 둘레 한 칸을 비워 뒤쪽 해와 겹친 경계를 또렷하게
local function cloud_gap(x, y, dy)
    local step = 2 / N
    return cloud_shape(x + step, y, dy) or cloud_shape(x - step, y, dy) or cloud_shape(x, y - step, dy)
end

local WEATHER_ICONS = {
    sunny = function(x, y) return sun(x, y, 0, 0, 1) end,
    partly = function(x, y)
        local c = cloud(x, y, 0.32)
        if c then return c end
        if cloud_gap(x, y, 0.32) then return nil end
        return sun(x, y, -0.32, -0.36, 0.68)
    end,
    cloudy = function(x, y)
        -- 뒤쪽 작은 구름(오른쪽 위, 어둡게) + 앞쪽 큰 구름(왼쪽 아래)
        local fx, fy = (x + 0.1) / 0.9, (y - 0.12) / 0.9
        local front = cloud(fx, fy, 0)
        if front then return front end
        if cloud_gap(fx, fy, 0) then return nil end
        local bx, by = (x - 0.32) / 0.62, (y + 0.42) / 0.62
        if cloud_shape(bx, by, 0) then return shade('Cloud', cloud_shape(bx, by - 0.2, 0) and 0.3 or 0.5) end
    end,
    rain = function(x, y)
        local c = cloud(x, y, -0.32, 'Storm')
        if c then return c end
        -- 기울어진 빗줄기, 아래로 갈수록 밝게
        if y > 0.3 and y < 0.98 and (x + y * 0.45 + 2) % 0.42 < 0.09 then return shade('Rain', 0.4 + (y - 0.3)) end
    end,
    snow = function(x, y)
        local c = cloud(x, y, -0.32)
        if c then return c end
        -- 눈송이 = 가운데 밝은 + 모양. 중심은 픽셀 중심(0.1 간격 + 0.05)에 맞춰야 모양이 안 깨짐
        local step = 2 / N
        for _, p in ipairs({ { -0.55, 0.45 }, { 0.05, 0.45 }, { 0.55, 0.55 }, { -0.25, 0.85 }, { 0.35, 0.85 } }) do
            local dx, dy = math.abs(x - p[1]), math.abs(y - p[2])
            if dx < step / 2 and dy < step / 2 then return shade('Snow', 1) end
            if (dx < step / 2 and dy < step * 1.5) or (dy < step / 2 and dx < step * 1.5) then return shade('Snow', 0.6) end
        end
    end,
    thunder = function(x, y)
        local c = cloud(x, y, -0.32, 'Storm')
        if c then return c end
        if near_segment(x, y, 0.18, 0.28, -0.1, 0.62, 0.09) or near_segment(x, y, -0.1, 0.62, 0.18, 0.6, 0.08)
            or near_segment(x, y, 0.18, 0.6, -0.08, 0.98, 0.07) then
            return shade('Bolt', 1.1 - (y - 0.28))
        end
    end,
    fog = function(x, y)
        -- 띠마다 엇갈리게, 아래 띠일수록 옅게
        for k, band in ipairs({ -0.6, -0.2, 0.2, 0.6 }) do
            local shift = (k % 2 == 0) and 0.15 or -0.15
            local half = 0.8 - math.abs(x - shift) -- 띠 끝으로 갈수록 옅게
            if math.abs(y - band) < 0.1 and half > 0 then
                return shade('Fog', 1 - k * 0.15 - (half < 0.25 and 0.3 or 0))
            end
        end
    end,
}

-- 원 안 칸들을 고정 시드로 섞은 순서. 매번 같은 자리에 입자가 찍히게
local DUST_CELLS = (function()
    local cells, seed = {}, 7
    for j = 0, N - 1 do
        for i = 0, N - 1 do
            if in_circle((i + 0.5) / N * 2 - 1, (j + 0.5) / N * 2 - 1, 0, 0, 0.95) then table.insert(cells, { i, j }) end
        end
    end
    for k = #cells, 2, -1 do
        seed = (seed * 1103515245 + 12345) % 2147483648
        local r = seed % k + 1
        cells[k], cells[r] = cells[r], cells[k]
    end
    return cells
end)()

-- 먼지 입자: 미세먼지 = 큰 입자(2x2), 초미세먼지 = 작은 입자(1px). 개수 = 농도, 색 = 등급
-- 입자끼리 붙으면 덩어리로 보여서 주변 한 칸은 비워 둠
local function dust_icon(big_key, big_count, small_key, small_count)
    local grid = {}
    local function free(i, j, w)
        for y = j - 1, j + w do
            for x = i - 1, i + w do
                if grid[y * N + x] then return false end
            end
        end
        return true
    end
    local function place(count, w, key)
        for _, cell in ipairs(DUST_CELLS) do
            if count == 0 then return end
            local i, j = cell[1], cell[2]
            if i + w <= N and j + w <= N and free(i, j, w) then
                for y = j, j + w - 1 do
                    for x = i, i + w - 1 do grid[y * N + x] = key end
                end
                count = count - 1
            end
        end
    end
    place(big_count, 2, big_key)
    place(small_count, 1, small_key)

    return function(x, y)
        return grid[math.floor((y + 1) / 2 * N) * N + math.floor((x + 1) / 2 * N)]
    end
end

-- 보름달 사진(pixabay)을 20x20으로 줄인 밝기 지도. 0~f = 밝기, '.' = 원 바깥
local MOON_MAP = {
    '.......489874.......',
    '.....8bccaa9aa6.....',
    '...0ba9889888aa92...',
    '..077a977aaa899aa2..',
    '..5697456898779bba..',
    '.44575455786557ba75.',
    '.456555568855558a96.',
    '25585556679666445a94',
    '64566677876576444777',
    '944577ab9688a9557658',
    'b5459798667acba7b86a',
    'a844667879abccdaab89',
    '6945457798bbccdd8a96',
    '.b85556677abcccdbbd.',
    '.ab9986866accdcdcdd.',
    '..dcb56876aeeddccd..',
    '..5dd999bcffedddd6..',
    '...6cbbccefffddd6...',
    '.....abcceffedc.....',
    '.......8de654.......',
}

-- 조명률로 햇빛 면(L)/그림자 면(S)을 나눔. 차오르는 달은 오른쪽, 기우는 달은 왼쪽이 밝음(북반구)
local function moon_icon(illumination, waxing)
    return function(x, y)
        local i, j = math.floor((x + 1) / 2 * N), math.floor((y + 1) / 2 * N)
        local ch = MOON_MAP[j + 1]:sub(i + 1, i + 1)
        if ch == '.' then return nil end
        local terminator = (1 - 2 * illumination) * math.sqrt(math.max(0, 1 - y * y))
        local lit = (waxing and x > terminator) or (not waxing and x < -terminator)
        -- ponytail: 가장자리 샘플이 배경과 섞여 너무 어두워지는 걸 하한 3으로 보정
        return (lit and 'L' or 'S') .. math.max(3, tonumber(ch, 16))
    end
end

local MOON_NAMES = {
    ['New Moon'] = '삭', ['Waxing Crescent'] = '초승달', ['First Quarter'] = '상현달', ['Waxing Gibbous'] = '차오르는 달',
    ['Full Moon'] = '보름달', ['Waning Gibbous'] = '기우는 달', ['Last Quarter'] = '하현달', ['Waning Crescent'] = '그믐달',
}

local NAMES = { sunny = '맑음', partly = '구름 조금', cloudy = '흐림', rain = '비', snow = '눈', thunder = '뇌우', fog = '안개' }
local NAME_HL = { sunny = 'WeatherSun', partly = 'WeatherSun', cloudy = 'WeatherCloud', rain = 'WeatherRain', snow = 'WeatherSnow', thunder = 'WeatherBolt', fog = 'WeatherFog' }

-- wttr.in(WWO) 날씨 코드 → 아이콘 종류. 목록에 없는 코드는 비로 처리
local KIND_BY_CODE = {
    [113] = 'sunny', [116] = 'partly', [119] = 'cloudy', [122] = 'cloudy',
    [143] = 'fog', [248] = 'fog', [260] = 'fog',
    [200] = 'thunder', [386] = 'thunder', [389] = 'thunder', [392] = 'thunder', [395] = 'thunder',
}
for _, code in ipairs({ 179, 227, 230, 323, 326, 329, 332, 335, 338, 350, 368, 371, 374, 377 }) do
    KIND_BY_CODE[code] = 'snow'
end

local function temp_hl(t)
    if t < 0 then return 'WeatherCold' end
    if t < 10 then return 'WeatherCool' end
    if t < 20 then return 'WeatherMild' end
    if t < 28 then return 'WeatherWarm' end
    return 'WeatherHot'
end

-- 환경부 기준 등급
local GRADES = { { '좋음', 'AirGood' }, { '보통', 'AirNormal' }, { '나쁨', 'AirBad' }, { '매우나쁨', 'AirWorst' } }

local function grade_index(value, limits)
    for i, limit in ipairs(limits) do
        if value <= limit then return i end
    end
    return 4
end

local SEP = { '   ·   ', 'Comment' }

local function seg_text(segs)
    return table.concat(vim.tbl_map(function(s) return s[1] end, segs))
end

local function width(segs) return vim.fn.strdisplaywidth(seg_text(segs)) end

-- 아이콘 열들을 한 행에 나란히. 각 열 = { rows = 아이콘 행들, label = 아래 라벨 세그먼트 }
local function columns(cols)
    local gap = { string.rep(' ', 6) }
    local out = {}
    local function append(i, segs)
        out[i] = out[i] or {}
        vim.list_extend(out[i], segs)
    end
    for c, col in ipairs(cols) do
        local w = math.max(N, width(col.label))
        local function centered(segs)
            local left = math.floor((w - width(segs)) / 2)
            return vim.list_extend({ { string.rep(' ', left) } }, vim.list_extend(vim.list_extend({}, segs), { { string.rep(' ', w - left - width(segs)) } }))
        end
        for i, row in ipairs(col.rows) do
            append(i, centered(row))
            if c < #cols then append(i, { gap }) end
        end
        append(#col.rows + 1, { { '' } })
        append(#col.rows + 2, centered(col.label))
        if c < #cols then append(#col.rows + 2, { gap }) end
    end
    return out
end

local function find_dashboard_buf()
    for _, buf in ipairs(vim.api.nvim_list_bufs()) do
        if vim.api.nvim_buf_is_loaded(buf) and vim.bo[buf].filetype == 'dashboard' then
            return buf
        end
    end
end

local function find_placeholder(buf, placeholder)
    for i, line in ipairs(vim.api.nvim_buf_get_lines(buf, 0, -1, false)) do
        if line:find(placeholder, 1, true) then
            return i
        end
    end
end

local function pad_for(w, win_width)
    return string.rep(' ', math.max(0, math.floor((win_width - w) / 2)))
end

-- blocks = { { rows = 세그먼트 행들, block = true|false }, ... } 사이에 빈 줄
-- block = true: 블록 단위 가운데 정렬(줄마다 하면 그림·표가 깨짐), false: 줄마다 가운데 정렬
local function render(placeholder, blocks)
    local buf = find_dashboard_buf()
    if not buf then return end

    local row = find_placeholder(buf, placeholder)
    if not row then return end

    apply_colors()

    local win_width = vim.api.nvim_win_get_width(vim.fn.bufwinid(buf))

    -- { 앞 여백, 세그먼트 목록 }
    local rows = {}
    for b, block in ipairs(blocks) do
        if b > 1 then table.insert(rows, { '', {} }) end
        local block_width = 0
        for _, segs in ipairs(block.rows) do block_width = math.max(block_width, width(segs)) end
        for _, segs in ipairs(block.rows) do
            table.insert(rows, { pad_for(block.block and block_width or width(segs), win_width), segs })
        end
    end

    local lines = vim.tbl_map(function(r) return (r[1] .. seg_text(r[2])):gsub('%s+$', '') end, rows)
    vim.bo[buf].modifiable = true
    vim.api.nvim_buf_set_lines(buf, row - 1, row, false, lines)
    vim.bo[buf].modifiable = false
    vim.bo[buf].modified = false -- 대시보드처럼 수정 표시를 지움. 안 지우면 다른 파일로 이동 시 E37

    local ns = vim.api.nvim_create_namespace('dashboard_weather')
    for i, r in ipairs(rows) do
        local col = #r[1]
        for _, seg in ipairs(r[2]) do
            if seg[2] then
                vim.api.nvim_buf_set_extmark(buf, ns, row - 2 + i, col, { end_col = col + #seg[1], hl_group = seg[2], priority = 5000 })
            end
            col = col + #seg[1]
        end
    end
end

local function curl(url, on_done)
    vim.system({ 'curl', '-s', '-m', '5', url }, { text = true }, function(r)
        on_done(r.code == 0 and r.stdout or '')
    end)
end

local function clamp(v, lo, hi) return math.max(lo, math.min(hi, v)) end

local function decode(stdout)
    local ok, data = pcall(vim.json.decode, stdout)
    return ok and type(data) == 'table' and data or nil
end

-- Open-Meteo는 지점이 하나면 객체, 여럿이면 배열로 응답
local function as_list(data)
    if data and data[1] == nil then return { data } end
    return data or {}
end

-- Open-Meteo(WMO) 날씨 코드 → 아이콘 종류
local function kind_from_wmo(code)
    if code == 0 then return 'sunny' end
    if code <= 2 then return 'partly' end
    if code == 3 then return 'cloudy' end
    if code == 45 or code == 48 then return 'fog' end
    if code >= 95 then return 'thunder' end
    if (code >= 71 and code <= 77) or code == 85 or code == 86 then return 'snow' end
    return 'rain'
end

local function air_grades(air)
    local g10, g25 = grade_index(air.pm10, { 30, 80, 150 }), grade_index(air.pm2_5, { 15, 35, 75 })
    return GRADES[g10], GRADES[g25]
end

-- 미세먼지 열 + 수치 줄. 데이터가 없으면 회색 입자 몇 개
local function dust_parts(air)
    if not air then
        return { rows = draw(dust_icon('WeatherFog', 3, 'WeatherFog', 6)), label = { { '미세먼지 정보 없음', 'Comment' } } }, nil
    end

    local g10, g25 = air_grades(air)
    local worst = grade_index(air.pm10, { 30, 80, 150 }) >= grade_index(air.pm2_5, { 15, 35, 75 }) and g10 or g25
    -- ponytail: 개수 환산은 눈대중. 매우나쁨 경계(150 / 75)에서 최대치가 되도록
    local icon = dust_icon(g10[2], clamp(math.floor(air.pm10 / 10 + 0.5), 1, 15),
        g25[2], clamp(math.floor(air.pm2_5 / 1.8 + 0.5), 2, 42))
    local col = { rows = draw(icon), label = { { '미세먼지 ' }, { worst[1], worst[2] } } }
    local line = {
        { string.format('미세먼지 %d ', air.pm10) }, { g10[1], g10[2] }, SEP,
        { string.format('초미세먼지 %d ', air.pm2_5) }, { g25[1], g25[2] },
    }
    return col, line
end

-- 셀 표 → 열마다 폭을 맞춘 세그먼트 행. cells[r][c] = 세그먼트 목록
local function table_rows(cells)
    local widths = {}
    for _, row in ipairs(cells) do
        for c, cell in ipairs(row) do widths[c] = math.max(widths[c] or 0, width(cell)) end
    end
    return vim.tbl_map(function(row)
        local segs = {}
        for c, cell in ipairs(row) do
            vim.list_extend(segs, cell)
            if c < #row then table.insert(segs, { string.rep(' ', widths[c] - width(cell) + 3) }) end
        end
        return segs
    end, cells)
end

-- 요약 표: 지명 | 날씨 기온 | 미세 | 초미세
local function others_block(weathers, airs)
    local cells = {}
    for i, place in ipairs(OTHERS) do
        local w, air = weathers[i] and weathers[i].current, airs[i + 1] and airs[i + 1].current
        local row = { { { place.name } } }
        if w then
            local kind = kind_from_wmo(w.weather_code)
            local temp = math.floor(w.temperature_2m + 0.5)
            table.insert(row, { { NAMES[kind], NAME_HL[kind] }, { ' ' }, { temp .. '°C', temp_hl(temp) } })
        else
            table.insert(row, { { '날씨 정보 없음', 'Comment' } })
        end
        if air then
            local g10, g25 = air_grades(air)
            table.insert(row, { { string.format('미세 %d ', air.pm10) }, { g10[1], g10[2] } })
            table.insert(row, { { string.format('초미세 %d ', air.pm2_5) }, { g25[1], g25[2] } })
        end
        table.insert(cells, row)
    end
    return { rows = table_rows(cells), block = true }
end

local function main_blocks(data, air)
    local cur = data.current_condition[1]
    local kind = KIND_BY_CODE[tonumber(cur.weatherCode)] or 'rain'
    local astro = data.weather[1].astronomy[1]
    local waxing = astro.moon_phase:find('Waxing') or astro.moon_phase == 'First Quarter'

    local weather_col = {
        rows = draw(WEATHER_ICONS[kind]),
        label = { { NAMES[kind], NAME_HL[kind] }, { ' ' }, { cur.temp_C .. '°C', temp_hl(tonumber(cur.temp_C)) } },
    }
    local dust_col, dust_line = dust_parts(air)
    local moon_col = {
        rows = draw(moon_icon(tonumber(astro.moon_illumination) / 100, waxing)),
        label = { { string.format('%s %s%%', MOON_NAMES[astro.moon_phase] or astro.moon_phase, astro.moon_illumination), 'WeatherMoon' } },
    }

    local texts = {
        { { MAIN.name, 'Comment' } },
        {
            { '체감 ' .. cur.FeelsLikeC .. '°C' }, SEP,
            { '습도 ' .. cur.humidity .. '%' }, SEP,
            { '바람 ' .. cur.windspeedKmph .. 'km/h' },
        },
    }
    if dust_line then table.insert(texts, dust_line) end
    return {
        { rows = columns({ weather_col, dust_col, moon_col }), block = true },
        { rows = texts, block = false },
    }
end

-- placeholder가 적힌 대시보드 줄을 날씨 블록으로 교체 (비동기, 요청 3개 동시)
function M.fill(placeholder)
    local main, others, airs
    local pending = 3
    local function done()
        pending = pending - 1
        if pending > 0 then return end
        vim.schedule(function()
            local blocks = main and main_blocks(main, airs[1] and airs[1].current)
                or { { rows = { { { '날씨 정보 없음', 'Comment' } } }, block = false } }
            table.insert(blocks, others_block(others, airs))
            render(placeholder, blocks)
        end)
    end

    curl(WEATHER_URL, function(out)
        main = decode(out)
        if main and not main.current_condition then main = nil end
        done()
    end)
    curl(OTHERS_URL, function(out) others = as_list(decode(out)); done() end)
    curl(AIR_URL, function(out) airs = as_list(decode(out)); done() end)
end

return M
