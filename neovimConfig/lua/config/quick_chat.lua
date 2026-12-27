-- QuickChat: claude CLI에 묻거나(<leader>Aq) 글을 고친다(<leader>Ae). PersonalToolsWithAI editor의 QuickChat과 같은 기능.
--   질문: 선택 범위(없으면 현재 버퍼)를 맥락으로 묻고 답을 우측 패널에 띄운다. 패널이 열려 있으면 그 아래에 그래프 줄기로 이어진다.
--         패널에서 i 이어서 질문, m 모델·Effort 설정, gy 답 복사(커서 턴), gY 전체 대화 복사, [[/]] 턴 이동, <C-c> 응답 취소, q 닫기(대화도 비운다).
--   편집: 선택 범위(블록 선택 포함)를 결과로 바꾼다(빠른 응답을 위해 기본 sonnet 사용). 선택이 없으면 커서 뒤에 넣는다. u 한 번으로 되돌린다.
-- 시스템 프롬프트는 nvim 설정 폴더의 quick_chat_prompts.md, 스니펫은 snippets.md(저장소의 Config/snippets.md. editor·웹 확장도 같은 파일을 쓴다). 목록에 없는 지시는 그대로 입력해 맨 아래 "직접 지시"로 실행한다(<C-g>는 바로 직접 지시).
local M = {}

local popup = require("config.highlights")
local ns = vim.api.nvim_create_namespace("quick_chat")

-- Nerd Font Powerline Extra(반원·사선) 및 아이콘 글리프
local L_CAP, R_CAP, SLOPE = "\u{e0b6}", "\u{e0b4}", "\u{e0b8}" --   
local ICON = {
    ask = "\u{f0625}",       -- 󰘥
    edit = "\u{f03eb}",      -- 󰏫
    direct = "\u{f0311}",    -- 󰌑
    claude = "\u{273b}",     -- ✻ (Claude CLI 공식 심볼)
    err = "\u{f0159}",       -- 󰅙
    cancel = "\u{f073a}",    -- 󰜺
    selection = "\u{f0485}", -- 󰒅
    clipboard = "\u{f014c}", -- 󰅌
    buffer = "\u{f0214}",    -- 󰈔
}
local TOKENS = {
    { key = "selection", icon = ICON.selection },
    { key = "clipboard", icon = ICON.clipboard },
    { key = "buffer",    icon = ICON.buffer },
}

-- 모델별 허용 Effort 범위(미지정 nil은 CLI 기본값 사용 → 플래그 충돌 방지). 편집(edit)은 지연을 막기 위해 항상 기본 sonnet을 쓴다.
local MODELS = {
    { id = "sonnet", label = "Sonnet", desc = "균형 잡힌 기본 모델",       efforts = { "low", "medium", "high", "xhigh", "max" } },
    { id = "opus",   label = "Opus",   desc = "깊은 추론 · 복잡한 분석",   efforts = { "low", "medium", "high", "xhigh", "max" } },
    { id = "haiku",  label = "Haiku",  desc = "빠르고 가벼운 응답",         efforts = { "low", "medium", "high", "xhigh" } },
}
local EFFORT_RANK = { low = 1, medium = 2, high = 3, xhigh = 4, max = 5 }
local EFFORT_DESC = {
    default = "모델 기본 추론 강도",
    low     = "빠른 응답 · 최소 추론",
    medium  = "보통 추론 강도",
    high    = "심층 추론",
    xhigh   = "고강도 확장 추론 (ultrathink)",
    max     = "최대 추론 예산 (시간 오래 걸림)",
}

local function find_model(id)
    for _, m in ipairs(MODELS) do
        if m.id == id then return m end
    end
    return MODELS[1]
end

local function clamp_effort(model_id, effort)
    if not effort or effort == "" or effort == "default" then return nil end
    local m = find_model(model_id)
    if vim.tbl_contains(m.efforts, effort) then return effort end
    local want = EFFORT_RANK[effort] or 3
    local best, best_rank
    for _, e in ipairs(m.efforts) do
        local r = EFFORT_RANK[e] or 0
        if r <= want and (not best_rank or r > best_rank) then best, best_rank = e, r end
    end
    return best or m.efforts[1]
end

local prefs = { model = "sonnet", effort = nil }

local function prefs_path()
    local ok, dir = pcall(vim.fn.stdpath, "state")
    return ok and dir and (dir .. "/quick_chat_prefs.json") or nil
end

local function load_prefs()
    local p = prefs_path()
    local f = p and io.open(p, "rb") or nil
    if not f then return end
    local raw = f:read("*a")
    f:close()
    local ok, data = pcall(vim.json.decode, raw)
    if ok and type(data) == "table" then
        prefs.model = find_model(data.model).id
        prefs.effort = clamp_effort(prefs.model, data.effort)
    end
end

local function save_prefs()
    local p = prefs_path()
    local f = p and io.open(p, "wb") or nil
    if not f then return end
    f:write(vim.json.encode({ model = prefs.model, effort = prefs.effort or vim.NIL }))
    f:close()
end

local function model_tag(model_id, effort)
    local m = find_model(model_id or prefs.model).id
    local e = effort ~= nil and effort or (model_id and nil or prefs.effort)
    return e and (m .. " · " .. e) or m
end

function M.get_prefs() return { model = prefs.model, effort = prefs.effort } end
function M.set_prefs(model_id, effort)
    prefs.model = find_model(model_id).id
    prefs.effort = clamp_effort(prefs.model, effort)
    save_prefs()
end

load_prefs()

-- extmark·Snacks.picker 공용 알약 뱃지( + 본문 + ) 조각 생성
local function pill(text, body_hl, cap_hl)
    cap_hl = cap_hl or (body_hl .. "Cap")
    return { { L_CAP, cap_hl }, { text, body_hl }, { R_CAP, cap_hl } }
end

local function shorten(s, max_chars)
    if vim.fn.strchars(s) <= max_chars then return s end
    return vim.fn.strcharpart(s, 0, max_chars - 1) .. "…"
end

local function stop_timer(timer)
    if timer and not timer:is_closing() then
        timer:stop()
        timer:close()
    end
end

-- "## [ask|edit] 이름" 아래가 지시문
function M.parse_snippets(md)
    local out = {}
    for _, line in ipairs(vim.split((md:gsub("^\239\187\191", ""):gsub("\r\n", "\n")), "\n")) do
        local header = line:match("^## (.+)")
        if header then
            local tag, name = header:match("^%[(%a+)%]%s*(.+)$")
            tag = tag and tag:lower()
            if tag ~= "ask" and tag ~= "edit" then tag, name = nil, header end
            out[#out + 1] = { name = vim.trim(name), mode = tag, prompt = "" }
        elseif #out > 0 then
            out[#out].prompt = out[#out].prompt .. line .. "\n"
        end
    end
    for _, s in ipairs(out) do s.prompt = vim.trim(s.prompt) end
    return vim.tbl_filter(function(s) return s.prompt ~= "" end, out)
end

-- {selection}·{clipboard}·{buffer}를 한 번에 바꾼다(넣은 글 안의 토큰은 다시 바꾸지 않는다). 비어 있으면 토큰을 그대로 둔다.
function M.expand(template, values)
    return (template:gsub("{(%l+)}", function(k)
        local v = values[k]
        return v and v ~= "" and v or nil
    end))
end

-- 시스템 클립보드와 buf 전체를 읽어 토큰을 바꾼다. {clipboard}가 필요한데 비어 있으면 알리고 nil
local function fill(template, selection, buf)
    local clip = vim.fn.getreg("+")
    if template:find("{clipboard}", 1, true) and clip == "" then
        vim.notify("클립보드가 비어 있습니다.", vim.log.levels.WARN)
        return nil
    end
    -- 이어서 질문하는 사이 원래 버퍼가 닫혔으면 {buffer}는 그대로 남는다
    local text = vim.api.nvim_buf_is_valid(buf) and table.concat(vim.api.nvim_buf_get_lines(buf, 0, -1, false), "\n") or nil
    return M.expand(template, { selection = selection, clipboard = clip, buffer = text })
end

-- 원문에 없던 바깥 코드 펜스로 감싸 오면 벗긴다
function M.unwrap(reply, target)
    if vim.startswith(vim.trim(target), "```") then return reply end
    return vim.trim(reply):match("^```[^\n]*\n(.*)\n```$") or reply
end

-- nvim 설정 폴더의 파일(저장소의 Config/)을 "## 이름" 단위로 읽는다. 부를 때마다 읽어 고친 내용이 바로 반영된다
local function read_sections(name)
    local path = vim.fs.joinpath(vim.fn.stdpath("config"), name)
    local f = io.open(path, "rb")
    if not f then
        vim.notify("QuickChat 파일이 없습니다: " .. path, vim.log.levels.WARN)
        return {}
    end
    local md = f:read("*a")
    f:close()
    return M.parse_snippets(md)
end

local function buf_text(buf, first, last)
    return table.concat(vim.api.nvim_buf_get_lines(buf, math.max(0, first), last, false), "\n")
end

-- 지금 선택(또는 커서)을 0-based 범위로 잡고 비주얼 모드를 나온다. 블록 선택(<C-v>)은 줄별 열 구간(spans) 목록을 함께 남긴다
local function capture()
    local buf, mode = vim.api.nvim_get_current_buf(), vim.fn.mode()
    local t = { buf = buf, text = "", name = vim.fn.expand("%:t") }
    if mode == "\22" then
        local regs = vim.fn.getregionpos(vim.fn.getpos("v"), vim.fn.getpos("."), { type = "\22" })
        t.block, t.spans = true, {}
        local texts = {}
        for i, r in ipairs(regs) do
            local sp, ep = r[1], r[2]
            local line = vim.fn.getline(sp[2])
            local scol, ecol
            if sp[3] == 0 then
                scol, ecol = #line, #line
            else
                -- off > 0이면 전각 글자나 탭 중간에 열 경계가 걸친 경우라 반쪽만 걸친 글자는 제외한다
                scol = sp[4] > 0 and math.min(#line, sp[3] + vim.str_utf_end(line, sp[3])) or (sp[3] - 1)
                ecol = ep[4] > 0 and (ep[3] - 1) or math.min(#line, ep[3])
                if ecol < scol then ecol = scol end
            end
            local seg = line:sub(scol + 1, ecol)
            t.spans[i] = { row = sp[2] - 1, scol = scol, ecol = ecol, text = seg }
            texts[i] = seg
        end
        t.srow, t.scol = t.spans[1].row, t.spans[1].scol
        t.erow, t.ecol = t.spans[#t.spans].row, t.spans[#t.spans].ecol
        t.text = table.concat(texts, "\n")
        vim.cmd.normal({ "\27", bang = true })
    elseif mode == "v" or mode == "V" then
        local a, b = vim.fn.getpos("v"), vim.fn.getpos(".")
        if a[2] > b[2] or (a[2] == b[2] and a[3] > b[3]) then a, b = b, a end
        local last = vim.fn.getline(b[2])
        t.srow, t.erow = a[2] - 1, b[2] - 1
        if mode == "V" then
            t.scol, t.ecol = 0, #last
        else
            t.scol = math.min(a[3] - 1, #vim.fn.getline(a[2]))
            -- 끝 글자는 여러 바이트일 수 있다(한글)
            t.ecol = b[3] > #last and #last or b[3] + vim.str_utf_end(last, b[3])
        end
        t.text = table.concat(vim.api.nvim_buf_get_text(buf, t.srow, t.scol, t.erow, t.ecol, {}), "\n")
        vim.cmd.normal({ "\27", bang = true })
    else
        local row, col = unpack(vim.api.nvim_win_get_cursor(0))
        local line = vim.api.nvim_get_current_line()
        t.srow = row - 1
        t.scol = line == "" and 0 or col + 1 + vim.str_utf_end(line, col + 1)
        t.erow, t.ecol = t.srow, t.scol
    end
    return t
end

-- 캡처한 대상의 요약 꼬리표(파일명:줄범위 또는 버퍼명)
local function target_summary(t, for_edit)
    local fname = t.name ~= "" and shorten(t.name, 22) or nil
    if t.block or t.text ~= "" then
        local range = t.srow == t.erow and tostring(t.srow + 1) or ("%d-%d"):format(t.srow + 1, t.erow + 1)
        local kind = t.block and "블록" or "선택"
        local suffix = t.block and " 블록" or ""
        return fname and (fname .. ":" .. range .. suffix) or ("%s %d줄"):format(kind, t.erow - t.srow + 1), true
    end
    if for_edit then return (fname and (fname .. " · ") or "") .. "커서 삽입", false end
    return fname or "현재 버퍼", false
end

local function run_claude(mode, input, cb, req_model, req_effort)
    local prompt
    for _, p in ipairs(read_sections("quick_chat_prompts.md")) do
        if p.name == mode then prompt = p.prompt end
    end
    if not prompt then return cb(nil, "quick_chat_prompts.md에 ## " .. mode .. " 프롬프트가 없습니다") end
    local model = mode == "ask" and (req_model or prefs.model) or "sonnet"
    local effort = mode == "ask" and clamp_effort(model, req_effort ~= nil and req_effort or prefs.effort) or nil
    local cmd = { "claude", "-p", "--model", model, "--system-prompt", prompt }
    if effort then vim.list_extend(cmd, { "--effort", effort }) end
    -- 질문은 웹 검색만 허용하고 편집은 도구를 모두 끈다. 전역 CLAUDE.md·플러그인·hook·MCP는 섞지 않는다.
    vim.list_extend(cmd, mode == "ask" and { "--tools", "WebSearch,WebFetch", "--allowedTools", "WebSearch,WebFetch" } or { "--tools", "" })
    vim.list_extend(cmd, { "--no-session-persistence", "--setting-sources", "", "--strict-mcp-config" })
    local ok, proc = pcall(vim.system, cmd, { stdin = input, cwd = vim.uv.os_tmpdir(), timeout = 300000 }, vim.schedule_wrap(function(r)
        if r.code == 0 then return cb(vim.trim((r.stdout:gsub("\r\n", "\n")))) end
        local why = vim.trim(r.stderr ~= "" and r.stderr or r.stdout)
        cb(nil, why ~= "" and why or ("claude 종료 코드 " .. r.code))
    end))
    if ok then return proc end
    cb(nil, "claude CLI를 실행하지 못했습니다: " .. proc)
end

-- ---- 답 패널 (2레인 대화 그래프 + Pill 뱃지) ----

local chat -- 열려 있는 패널. 하나만 두고 새 질문은 아래에 이어 붙인다

-- 좌측 statuscolumn에 2레인(파란 세션 줄기 + 주황 답변 가지) 커밋 그래프 스타일 타임라인을 그린다.
-- 버퍼 본문과 분리되어 있어 줄바꿈(wrap)된 문단에서도 선이 끊기지 않고, 복사할 때 기호가 섞이지 않는다.
function M._statuscol()
    local c = chat
    if not (c and #c.turns > 0) then return "     " end
    local row, vnum = vim.v.lnum - 1, vim.v.virtnum
    if row == c.prompt_row then
        return vnum == 0 and "%#QuickChatGraphIdle# ○   %*" or "     "
    end
    for _, t in ipairs(c.turns) do
        if row >= t.q_row and row <= t.merge_row then
            local br = (t.state == "error" or t.state == "cancelled") and "QuickChatGraphErr" or "QuickChatGraphClaude"
            if row == t.q_row then
                local dot = vnum == 0 and (t.idx == #c.turns and "◉" or "●") or "│"
                return "%#QuickChatGraphSpine# " .. dot .. "   %*"
            elseif row == t.branch_row then
                return vnum == 0 and ("%#QuickChatGraphSpine# ├%#" .. br .. "#─╮ %*") or ("%#QuickChatGraphSpine# │ %#" .. br .. "#│ %*")
            elseif row == t.claude_row then
                local dot = vnum == 0 and (t.state == "pending" and "○" or "●") or "│"
                return "%#QuickChatGraphSpine# │ %#" .. br .. "#" .. dot .. " %*"
            elseif row <= t.ans_end then
                return "%#QuickChatGraphSpine# │ %#" .. br .. "#│ %*"
            else -- t.merge_row
                if t.state == "pending" then
                    return vnum == 0 and ("%#QuickChatGraphIdle# ○ %#" .. br .. "#╰─%*") or "     "
                end
                return vnum == 0 and ("%#QuickChatGraphSpine# ├%#" .. br .. "#─╯ %*") or ("%#QuickChatGraphSpine# │   %*")
            end
        end
    end
    return "%#QuickChatGraphSpine# │   %*"
end

local function update_winbar(c)
    if not (c and vim.api.nvim_win_is_valid(c.win)) then return end
    local w = vim.api.nvim_win_get_width(c.win)
    local brand = ("%%#QuickChatBar# %s QuickChat %%#QuickChatWinSlope#%s%%#QuickChatWinBar# "):format(ICON.claude, SLOPE)
    local mchip = ("%%#QuickChatWinChipCap#%s%%#QuickChatWinChip# %s %%#QuickChatWinChipCap#%s"):format(
        L_CAP, model_tag(prefs.model, prefs.effort), R_CAP
    )
    local status = mchip
    local keys
    if c.proc and #c.turns > 0 then
        local sec = (vim.uv.hrtime() - c.turns[#c.turns].started) / 1e9
        status = mchip .. (" %%#QuickChatWinRunCap#%s%%#QuickChatWinRun# %s %.1fs %%#QuickChatWinRunCap#%s"):format(
            L_CAP, Snacks.util.spinner(), sec, R_CAP
        )
        keys = "%#QuickChatWinKey#<C-c>%#QuickChatWinBar# 취소  %#QuickChatWinKey#q%#QuickChatWinBar# 닫기 "
    else
        if #c.turns > 0 then
            status = mchip .. (" %%#QuickChatWinChipCap#%s%%#QuickChatWinChip# ● %d턴 %%#QuickChatWinChipCap#%s"):format(L_CAP, #c.turns, R_CAP)
        end
        if w >= 74 then
            keys = "%#QuickChatWinKey#i%#QuickChatWinBar# 질문  %#QuickChatWinKey#m%#QuickChatWinBar# 모델  "
                .. "%#QuickChatWinKey#gy/gY%#QuickChatWinBar# 복사  %#QuickChatWinKey#[[ ]]%#QuickChatWinBar# 이동  %#QuickChatWinKey#q%#QuickChatWinBar# 닫기 "
        elseif w >= 54 then
            keys = "%#QuickChatWinKey#i%#QuickChatWinBar# 질문  %#QuickChatWinKey#m%#QuickChatWinBar# 모델  %#QuickChatWinKey#gy%#QuickChatWinBar# 복사  %#QuickChatWinKey#q%#QuickChatWinBar# 닫기 "
        else
            keys = "%#QuickChatWinKey#i%#QuickChatWinBar#·%#QuickChatWinKey#m%#QuickChatWinBar#·%#QuickChatWinKey#gy%#QuickChatWinBar#·%#QuickChatWinKey#q%#QuickChatWinBar# "
        end
    end
    vim.wo[c.win][0].winbar = brand .. status .. "%#QuickChatWinBar#%<%=" .. keys
end

local function set_lines(first, last, lines)
    vim.bo[chat.buf].modifiable = true
    vim.api.nvim_buf_set_lines(chat.buf, first, last, false, lines)
    vim.bo[chat.buf].modifiable = false
end

-- row(0-based)를 패널 맨 위로 올린다
local function scroll_to(row)
    if not vim.api.nvim_win_is_valid(chat.win) then return end
    vim.api.nvim_win_set_cursor(chat.win, { row + 1, 0 })
    vim.api.nvim_win_call(chat.win, function() vim.cmd("normal! zt") end)
end

-- Claude 상태 알약 뱃지를 현재 상태(대기·완료·취소·오류)에 맞춰 갱신한다
local function draw_claude_badge(c, turn)
    if not vim.api.nvim_buf_is_valid(c.buf) then return end
    local sec = turn.elapsed or ((vim.uv.hrtime() - turn.started) / 1e9)
    local tag = turn.model_tag and (" · " .. turn.model_tag) or ""
    local chunks, meta
    if turn.state == "pending" then
        chunks = pill((" %s Claude%s "):format(Snacks.util.spinner(), tag), "QuickChatClaude")
        meta = ("  생각 중… %.1fs"):format(sec)
    elseif turn.state == "done" then
        chunks = pill((" %s Claude%s "):format(ICON.claude, tag), "QuickChatClaude")
        meta = ("  %.1fs"):format(sec)
    elseif turn.state == "cancelled" then
        chunks = pill((" %s 취소됨%s "):format(ICON.cancel, tag), "QuickChatErr")
        meta = ("  %.1fs"):format(sec)
    else
        chunks = pill((" %s 오류%s "):format(ICON.err, tag), "QuickChatErr")
        meta = ("  %.1fs"):format(sec)
    end
    chunks[#chunks + 1] = { meta, "QuickChatMeta" }
    turn.claude_mark = vim.api.nvim_buf_set_extmark(c.buf, ns, turn.claude_row, 0, {
        id = turn.claude_mark, virt_text = chunks, virt_text_pos = "overlay",
    })
end

-- label은 패널에 보일 짧은 질문, question은 실제로 보내는 글, ctx_badge는 새 맥락이 잡혔을 때 우측에 띄울 파일·범위 알약
local function send(label, question, ctx_badge)
    local c = chat
    local history_xml = vim.tbl_map(function(t) return ("<q>%s</q>\n<a>%s</a>"):format(t.q, t.a) end, c.history)
    local input = ("%s\n<history>\n%s\n</history>\n<question>\n%s\n</question>"):format(c.context, table.concat(history_xml, "\n"), question)

    local first = #c.turns == 0
    if c.prompt_mark then
        pcall(vim.api.nvim_buf_del_extmark, c.buf, ns, c.prompt_mark)
        c.prompt_mark = nil
    end
    c.prompt_row = nil

    -- 이전 턴의 마지막 빈 줄(prompt_row였던 줄)이 자연스럽게 턴 사이 연결 줄기(│)가 되고 그 아래에 새 턴을 붙인다
    local q_row = first and 0 or vim.api.nvim_buf_line_count(c.buf)
    local clean_label = (label:gsub("\n.*", " …"))
    set_lines(first and 0 or -1, -1, { clean_label, "", "", "", "" })

    local req_model, req_effort = prefs.model, prefs.effort
    local turn = {
        idx = #c.turns + 1,
        question = question,
        label = clean_label,
        ctx_badge = ctx_badge,
        model_tag = model_tag(req_model, req_effort),
        time = os.date("%H:%M"),
        started = vim.uv.hrtime(),
        state = "pending",
        q_row = q_row,
        branch_row = q_row + 1,
        claude_row = q_row + 2,
        ans_start = q_row + 3,
        ans_end = q_row + 3,
        merge_row = q_row + 4,
    }
    c.turns[#c.turns + 1] = turn

    -- 질문 줄: 좌측 알약(󰘥 질문) + 우측 맥락 파일 알약·시각. 가상 텍스트라 복사에 섞이지 않는다
    local q_tag = turn.idx > 1 and (" %s 질문 #%d "):format(ICON.ask, turn.idx) or (" %s 질문 "):format(ICON.ask)
    local left_vt = pill(q_tag, "QuickChatAsk", "QuickChatAskQCap")
    left_vt[#left_vt + 1] = { "  ", "QuickChatQuestion" }
    vim.api.nvim_buf_set_extmark(c.buf, ns, q_row, 0, {
        line_hl_group = "QuickChatQuestion", virt_text = left_vt, virt_text_pos = "inline",
    })

    local right_vt = {}
    if ctx_badge then
        vim.list_extend(right_vt, pill(" " .. ctx_badge .. " ", "QuickChatCtx", "QuickChatCtxCap"))
        right_vt[#right_vt + 1] = { "  " .. turn.time .. " ", "QuickChatQMeta" }
    else
        right_vt[#right_vt + 1] = { " " .. turn.time .. " ", "QuickChatQMeta" }
    end
    vim.api.nvim_buf_set_extmark(c.buf, ns, q_row, 0, {
        virt_text = right_vt, virt_text_pos = "right_align",
    })

    draw_claude_badge(c, turn)
    turn.wait_mark = vim.api.nvim_buf_set_extmark(c.buf, ns, turn.ans_start, 0, {
        virt_text = { { "응답을 기다리고 있습니다… (<C-c> 취소)", "Comment" } }, virt_text_pos = "overlay",
    })
    update_winbar(c)
    scroll_to(q_row)

    local done = false
    local function finish(state, body)
        if done then return end
        done = true
        stop_timer(c.timer)
        c.timer, c.proc, c.cancel = nil, nil, nil
        if c ~= chat or not vim.api.nvim_buf_is_valid(c.buf) then return end

        if turn.wait_mark then
            pcall(vim.api.nvim_buf_del_extmark, c.buf, ns, turn.wait_mark)
            turn.wait_mark = nil
        end

        turn.state = state
        turn.elapsed = (vim.uv.hrtime() - turn.started) / 1e9
        local ans_lines = vim.split(body, "\n")
        turn.ans_end = turn.ans_start + #ans_lines - 1
        turn.merge_row = turn.ans_end + 1
        c.prompt_row = turn.merge_row + 1
        vim.list_extend(ans_lines, { "", "" }) -- merge_row(├─╯) + prompt_row(○)
        set_lines(turn.ans_start, -1, ans_lines)

        draw_claude_badge(c, turn)
        c.prompt_mark = vim.api.nvim_buf_set_extmark(c.buf, ns, c.prompt_row, 0, {
            virt_text = { { "i 질문 · m 모델 · gy/gY 복사 · [[ ]] 이동 · q 닫기", "QuickChatMeta" } },
            virt_text_pos = "overlay",
        })
        update_winbar(c)
        scroll_to(q_row)
    end

    c.timer = vim.uv.new_timer()
    c.timer:start(80, 80, vim.schedule_wrap(function()
        if done or c ~= chat or not vim.api.nvim_buf_is_valid(c.buf) then return stop_timer(c.timer) end
        draw_claude_badge(c, turn)
        update_winbar(c)
    end))

    local proc
    c.cancel = function()
        if proc then pcall(function() proc:kill("sigterm") end) end
        finish("cancelled", "_(요청을 취소했습니다)_")
    end
    proc = run_claude("ask", input, function(text, err)
        if done then return end
        if text then
            turn.answer = text
            c.answer = text
            table.insert(c.history, { q = question, a = text })
            finish("done", text)
        else
            finish("error", "실패: " .. err)
        end
    end, req_model, req_effort)
    if not done then c.proc = proc end
end

-- 커서가 놓인 위치에 해당하는 턴을 찾는다
local function turn_at_cursor(c)
    if not vim.api.nvim_win_is_valid(c.win) then return c.turns[#c.turns] end
    local crow = vim.api.nvim_win_get_cursor(c.win)[1] - 1
    local hit
    for _, t in ipairs(c.turns) do
        if crow >= t.q_row then hit = t end
    end
    return hit or c.turns[#c.turns]
end

local function jump_turn(c, delta)
    if #c.turns == 0 or not vim.api.nvim_win_is_valid(c.win) then return end
    local crow = vim.api.nvim_win_get_cursor(c.win)[1] - 1
    local target
    if delta < 0 then
        for i = #c.turns, 1, -1 do
            if c.turns[i].q_row < crow then target = c.turns[i]; break end
        end
    else
        for i = 1, #c.turns do
            if c.turns[i].q_row > crow then target = c.turns[i]; break end
        end
    end
    if target then scroll_to(target.q_row) end
end

local function open_panel()
    local c = { history = {}, turns = {}, buf = vim.api.nvim_create_buf(false, true) }
    chat = c
    vim.bo[c.buf].bufhidden = "wipe"
    c.win = vim.api.nvim_open_win(c.buf, true, { split = "right", win = -1, width = math.floor(vim.o.columns * 0.42) })
    vim.bo[c.buf].filetype = "markdown"
    vim.bo[c.buf].modifiable = false
    local wo = vim.wo[c.win][0] -- [0]: 이 버퍼에만. 창에 다른 버퍼가 오면 원래 설정으로 돌아간다
    wo.wrap, wo.linebreak = true, true
    wo.number, wo.relativenumber = false, false
    wo.signcolumn, wo.foldcolumn = "no", "0"
    wo.fillchars = "eob: "
    wo.statuscolumn = "%!v:lua.require('config.quick_chat')._statuscol()"
    wo.winfixwidth, wo.winfixbuf = true, true
    wo.winhighlight = "WinBar:QuickChatWinBar,WinBarNC:QuickChatWinBar"
    update_winbar(c)

    local function map(key, fn, desc) vim.keymap.set("n", key, fn, { buffer = c.buf, nowait = true, desc = desc }) end
    map("q", function()
        if pcall(vim.api.nvim_win_close, c.win, true) then return end
        -- 마지막 남은 창이면 닫을 수 없으니 빈 버퍼로 바꾼다
        vim.wo[c.win].winfixbuf, vim.wo[c.win].winfixwidth = false, false
        vim.cmd.enew()
    end, "닫기")
    map("<C-c>", function()
        if c.cancel then c.cancel() end
    end, "응답 취소")
    map("gy", function()
        local t = turn_at_cursor(c)
        local ans = (t and t.answer) or c.answer
        if not ans then return end
        vim.fn.setreg("+", ans)
        vim.notify(#c.turns > 1 and t and t.answer and ("#%d번 답을 복사했습니다."):format(t.idx) or "답을 복사했습니다.")
    end, "답 복사")
    map("gY", function()
        local blocks = {}
        for _, t in ipairs(c.turns) do
            if t.answer then blocks[#blocks + 1] = ("## Q. %s\n\n%s"):format(t.question, t.answer) end
        end
        if #blocks == 0 then return end
        vim.fn.setreg("+", table.concat(blocks, "\n\n---\n\n"))
        vim.notify(("대화 %d턴을 모두 복사했습니다."):format(#blocks))
    end, "전체 대화 복사")
    map("[[", function() jump_turn(c, -1) end, "이전 질문으로 이동")
    map("]]", function() jump_turn(c, 1) end, "다음 질문으로 이동")
    map("m", function() M.select_model() end, "모델 · Effort 설정")
    map("i", function()
        if c.proc then return vim.notify("아직 답하는 중입니다.") end
        -- snacks가 입력할 때마다 창 옵션을 다시 넣으므로 색은 설정으로 넘긴다
        local wo = { winhighlight = "NormalFloat:SnacksInputNormal,FloatBorder:PopupClaude,FloatTitle:PopupClaude" }
        Snacks.input({ prompt = ICON.claude .. " 이어서 질문 ", win = { wo = wo } }, function(q)
            if not q or vim.trim(q) == "" or not vim.api.nvim_buf_is_valid(c.buf) then return end
            local question = fill(q, c.selection, c.source)
            if question then send(q, question) end
        end)
    end, "이어서 질문")
    -- 창 크기가 바뀌면 상단 바 단축키 요약을 폭에 맞춰 다시 그린다
    local resize_au = vim.api.nvim_create_autocmd("WinResized", { callback = function() update_winbar(c) end })
    -- 닫으면 타이머와 답하던 claude도 함께 정리한다
    vim.api.nvim_create_autocmd("BufWipeout", { buffer = c.buf, once = true, callback = function()
        pcall(vim.api.nvim_del_autocmd, resize_au)
        stop_timer(c.timer)
        if c.proc then c.proc:kill("sigterm") end
        if chat == c then chat = nil end
    end })
end

-- 답하는 중이면 알리고 true
local function busy()
    if not (chat and chat.proc and vim.api.nvim_buf_is_valid(chat.buf)) then return false end
    vim.notify("QuickChat이 아직 답하는 중입니다.")
    return true
end

-- ---- 실행 ----

local function item(source, text) return ('<item source="%s">\n%s\n</item>'):format(source, text) end

function M.ask(t, label, instruction)
    if busy() then return end
    local parts
    if t.text ~= "" then
        local src = (t.block and "블록 선택 영역 (" or "선택 영역 (") .. (t.name ~= "" and t.name or "현재 버퍼") .. ")"
        parts = item(src, t.text) .. "\n" .. item("주변 줄", buf_text(t.buf, t.srow - 35, t.erow + 36))
    else
        -- ponytail: 큰 파일은 커서 앞뒤 1000줄만 보낸다
        parts = item(t.name ~= "" and t.name or "이름 없는 버퍼", buf_text(t.buf, t.srow - 1000, t.srow + 1001))
    end
    local summary, is_sel = target_summary(t, false)
    local badge = (is_sel and ICON.selection or ICON.buffer) .. " " .. summary
    if chat and vim.api.nvim_buf_is_valid(chat.buf) then
        if vim.api.nvim_win_is_valid(chat.win) then
            vim.api.nvim_set_current_win(chat.win)
        else
            open_panel()
        end
    else
        open_panel()
    end
    chat.context = "<context>\n" .. parts .. "\n</context>"
    chat.selection, chat.source = t.text, t.buf -- 이어서 질문할 때 {selection}·{buffer}에 넣는다
    send(label, instruction, badge)
end

function M.edit(t, instruction, label)
    if not vim.bo[t.buf].modifiable then return vim.notify("고칠 수 없는 버퍼입니다.", vim.log.levels.WARN) end
    -- 기다리는 동안 다른 곳을 고쳐도 자리를 놓치지 않게 extmark로 잡아 둔다(블록 선택은 줄별 구간마다 잡는다)
    local spans = t.spans or { { row = t.srow, scol = t.scol, erow = t.erow, ecol = t.ecol, text = t.text } }
    local marks = {}
    local started = vim.uv.hrtime()
    local short_label = label and shorten((label:gsub("%s+", " ")), 18) or nil
    local function spinner_vt()
        local vt = { { " " } }
        vim.list_extend(vt, pill((" %s AI 편집 "):format(Snacks.util.spinner()), "QuickChatEdit"))
        local tail = ("  %s%.1fs "):format(short_label and (short_label .. " · ") or "", (vim.uv.hrtime() - started) / 1e9)
        vt[#vt + 1] = { tail, "QuickChatMeta" }
        return vt
    end
    for i, s in ipairs(spans) do
        marks[i] = vim.api.nvim_buf_set_extmark(t.buf, ns, s.row, s.scol, {
            end_row = s.erow or s.row, end_col = s.ecol, hl_group = "QuickChatEditTarget",
            virt_text = i == 1 and spinner_vt() or nil, virt_text_pos = i == 1 and "eol" or nil,
        })
    end
    local timer = vim.uv.new_timer()
    timer:start(80, 80, vim.schedule_wrap(function()
        if timer:is_closing() or not vim.api.nvim_buf_is_valid(t.buf) then return stop_timer(timer) end
        local row, col, d = unpack(vim.api.nvim_buf_get_extmark_by_id(t.buf, ns, marks[1], { details = true }))
        if row then
            marks[1] = vim.api.nvim_buf_set_extmark(t.buf, ns, row, col, {
                id = marks[1], end_row = d.end_row, end_col = d.end_col, hl_group = "QuickChatEditTarget",
                virt_text = spinner_vt(), virt_text_pos = "eol",
            })
        end
    end))
    local block_note = (t.block and #spans > 1)
        and ("\n<block_mode lines=\"%d\">사각 블록(열 구간) 선택입니다. 각 줄의 선택 열 자리에 순서대로 들어갈 결과만 정확히 %d줄로 출력하세요.</block_mode>")
            :format(#spans, #spans)
        or ""
    local input = ("<file>%s</file>\n<surrounding_context>\n%s\n</surrounding_context>\n<target>\n%s\n</target>%s\n<instruction>\n%s\n</instruction>")
        :format(t.name, buf_text(t.buf, t.srow - 15, t.erow + 16), t.text, block_note, instruction)
    run_claude("edit", input, function(text, err)
        stop_timer(timer)
        if not vim.api.nvim_buf_is_valid(t.buf) then return end
        local coords, changed = {}, false
        for i, m in ipairs(marks) do
            local row, col, d = unpack(vim.api.nvim_buf_get_extmark_by_id(t.buf, ns, m, { details = true }))
            vim.api.nvim_buf_del_extmark(t.buf, ns, m)
            if not row then
                changed = true
            else
                coords[i] = { row = row, col = col, erow = d.end_row, ecol = d.end_col }
                local now = table.concat(vim.api.nvim_buf_get_text(t.buf, row, col, d.end_row, d.end_col, {}), "\n")
                if now ~= spans[i].text then changed = true end
            end
        end
        if not text then return vim.notify("QuickChat 실패: " .. err, vim.log.levels.ERROR) end
        text = M.unwrap(text, t.text)
        if changed then
            vim.fn.setreg("+", text)
            return vim.notify("그 사이 원문이 바뀌어 적용하지 않고 결과를 클립보드에 넣었습니다.", vim.log.levels.WARN)
        end
        local lines = vim.split(text, "\n", { plain = true })
        if t.block and #coords > 1 then
            if #lines ~= #coords then
                vim.fn.setreg("+", text)
                return vim.notify(("블록 선택(%d줄)과 결과(%d줄)의 줄 수가 달라 클립보드에 넣었습니다."):format(#coords, #lines), vim.log.levels.WARN)
            end
            vim.api.nvim_buf_call(t.buf, function()
                for i = #coords, 1, -1 do
                    if i < #coords then pcall(vim.cmd.undojoin) end
                    local c = coords[i]
                    vim.api.nvim_buf_set_text(t.buf, c.row, c.col, c.erow, c.ecol, { lines[i] })
                end
            end)
        else
            local c = coords[1]
            vim.api.nvim_buf_set_text(t.buf, c.row, c.col, c.erow, c.ecol, lines)
        end
        vim.notify("편집을 적용했습니다. (u로 되돌리기)")
    end)
end

-- 모델별 허용 Effort 범위만 펼쳐 보여 주어 잘못된 플래그 조합을 원천 차단한다
function M.select_model(on_done)
    local items = {}
    for _, m in ipairs(MODELS) do
        local choices = vim.list_extend({ "default" }, m.efforts)
        for _, e in ipairs(choices) do
            local eff = e ~= "default" and e or nil
            local active = prefs.model == m.id and prefs.effort == eff
            local label = eff and (m.label .. " · " .. eff) or (m.label .. " (기본)")
            items[#items + 1] = {
                text = m.id .. " " .. label .. " " .. e,
                model = m,
                effort = eff,
                effort_key = e,
                label = label,
                active = active,
            }
        end
    end
    Snacks.picker({
        title = (" %s QuickChat 모델 · Effort (현재: %s) "):format(ICON.claude, model_tag(prefs.model, prefs.effort)),
        layout = { preset = "select" },
        items = items,
        format = function(it)
            local out = pill((" %s %s "):format(ICON.claude, it.model.label), it.active and "QuickChatClaude" or "QuickChatChip")
            out[#out + 1] = { "  " }
            vim.list_extend(out, pill((" %s "):format(it.effort or "기본"), it.effort and "QuickChatAsk" or "QuickChatChip"))
            if it.active then out[#out + 1] = { "  ● 현재 선택", "QuickChatWinKey" } end
            out[#out + 1] = { "  " .. (EFFORT_DESC[it.effort_key] or it.model.desc), "Comment" }
            return out
        end,
        on_show = function(picker)
            for _, w in pairs(picker.layout.box_wins) do popup.paint(w.win, "PopupClaude") end
            popup.paint(picker.input.win.win, "PopupClaude")
        end,
        confirm = function(picker, it)
            picker:close()
            if not it then return end
            M.set_prefs(it.model.id, it.effort)
            if chat and vim.api.nvim_win_is_valid(chat.win) then update_winbar(chat) end
            vim.notify(("QuickChat 모델: %s"):format(model_tag(prefs.model, prefs.effort)))
            if on_done then vim.schedule(on_done) end
        end,
    })
end

function M.open(mode, captured)
    if mode == "ask" and busy() then return end
    local t = captured or capture()
    if not t then return end
    local all = read_sections("snippets.md")
    local summary = target_summary(t, mode == "edit")

    local function run(s)
        local instruction = fill(s.prompt, t.text, t.buf)
        if not instruction then return end
        if (s.mode or mode) == "edit" then M.edit(t, instruction, s.name) else M.ask(t, s.name, instruction) end
    end
    local function direct(picker)
        local q = vim.trim(picker.input:get())
        picker:close()
        if q ~= "" then vim.schedule(function() run({ name = q, prompt = q }) end) end
    end
    local function pick_model(picker)
        picker:close()
        vim.schedule(function() M.select_model(function() M.open(mode, t) end) end)
    end

    local mtag = mode == "ask" and (" [" .. model_tag(prefs.model, prefs.effort) .. "]") or ""
    Snacks.picker({
        title = (" %s QuickChat %s%s · %s "):format(ICON.claude, mode == "edit" and "편집" or "질문", mtag, summary),
        layout = { preset = "select" },
        live = true, -- 입력할 때마다 finder를 다시 불러 맨 아래에 "직접 지시" 줄을 붙인다
        finder = function(_, ctx)
            local q = vim.trim(ctx.filter.search)
            local hits = q == "" and all or vim.fn.matchfuzzy(all, q, { key = "name" })
            local items = vim.tbl_map(function(s)
                return { text = s.name, snippet = s }
            end, hits)
            if q ~= "" then items[#items + 1] = { text = q, direct = true, snippet = { name = q, prompt = q } } end
            return items
        end,
        format = function(it)
            local s = it.snippet
            local m = it.direct and "direct" or (s.mode or mode)
            local out = m == "direct" and pill((" %s 직접 "):format(ICON.direct), "QuickChatDirect")
                or m == "edit" and pill((" %s 편집 "):format(ICON.edit), "QuickChatEdit")
                or pill((" %s 질문 "):format(ICON.ask), "QuickChatAsk")
            out[#out + 1] = { "  " .. s.name, "SnacksPickerLabel" }
            for _, tk in ipairs(TOKENS) do
                if s.prompt:find("{" .. tk.key .. "}", 1, true) then
                    out[#out + 1] = { "  " }
                    vim.list_extend(out, pill((" %s %s "):format(tk.icon, tk.key), "QuickChatChip"))
                end
            end
            if not it.direct then
                local preview = shorten(vim.trim((s.prompt:gsub("%s+", " "))), 36)
                out[#out + 1] = { "  " .. preview, "Comment" }
            end
            return out
        end,
        on_show = function(picker)
            for _, w in pairs(picker.layout.box_wins) do popup.paint(w.win, "PopupClaude") end
            popup.paint(picker.input.win.win, "PopupClaude")
        end,
        confirm = function(picker, it)
            picker:close()
            if it then vim.schedule(function() run(it.snippet) end) end
        end,
        actions = { direct = direct, pick_model = pick_model },
        win = { input = { keys = {
            ["<C-g>"] = { "direct", mode = { "i", "n" } },
            ["<C-o>"] = { "pick_model", mode = { "i", "n" } },
        } } },
    })
end

vim.keymap.set({ "n", "x" }, "<leader>Aq", function() M.open("ask") end, { desc = "QuickChat 질문" })
vim.keymap.set({ "n", "x" }, "<leader>Ae", function() M.open("edit") end, { desc = "QuickChat 편집" })
vim.keymap.set("n", "<leader>Am", function() M.select_model() end, { desc = "QuickChat 모델 · Effort 설정" })

return M
