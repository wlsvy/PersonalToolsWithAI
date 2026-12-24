-- QuickChat: claude CLI에 묻거나(<leader>Aq) 글을 고친다(<leader>Ae). PersonalToolsWithAI editor의 QuickChat과 같은 기능.
--   질문: 선택 범위(없으면 현재 버퍼)를 맥락으로 묻고 답을 우측 패널에 띄운다. 패널이 열려 있으면 그 아래에 이어진다. 패널에서 i 이어서 질문, y 답 복사, q 닫기(대화도 비운다).
--   편집: 선택 범위를 결과로 바꾼다. 선택이 없으면 커서 뒤에 넣는다. u 한 번으로 되돌린다.
-- 시스템 프롬프트는 nvim 설정 폴더의 quick_chat_prompts.md, 스니펫은 snippets.md(저장소의 Config/snippets.md. editor·웹 확장도 같은 파일을 쓴다). 목록에 없는 지시는 그대로 입력해 맨 아래 "직접 지시"로 실행한다(<C-g>는 바로 직접 지시).
local M = {}

local popup = require("config.highlights")
local ns = vim.api.nvim_create_namespace("quick_chat")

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

-- 지금 선택(또는 커서)을 0-based [srow,scol)~[erow,ecol) 범위로 잡고 비주얼 모드를 나온다
local function capture()
    local buf, mode = vim.api.nvim_get_current_buf(), vim.fn.mode()
    local t = { buf = buf, text = "", name = vim.fn.expand("%:t") }
    if mode == "\22" then
        vim.notify("QuickChat은 블록 선택을 지원하지 않습니다.", vim.log.levels.WARN)
        return nil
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

local function run_claude(mode, input, cb)
    local prompt
    for _, p in ipairs(read_sections("quick_chat_prompts.md")) do
        if p.name == mode then prompt = p.prompt end
    end
    if not prompt then return cb(nil, "quick_chat_prompts.md에 ## " .. mode .. " 프롬프트가 없습니다") end
    local cmd = { "claude", "-p", "--model", "sonnet", "--system-prompt", prompt }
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

-- ---- 답 패널 ----

local chat -- 열려 있는 패널. 하나만 두고 새 질문은 아래에 이어 붙인다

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

-- label은 패널에 보일 짧은 질문, question은 실제로 보내는 글
local function send(label, question)
    local c = chat
    local turns = vim.tbl_map(function(t) return ("<q>%s</q>\n<a>%s</a>"):format(t.q, t.a) end, c.history)
    local input = ("%s\n<history>\n%s\n</history>\n<question>\n%s\n</question>"):format(c.context, table.concat(turns, "\n"), question)

    -- 질문 줄은 파란 띠, 답은 주황 "Claude" 표시 아래에 둔다. 표시는 가상 텍스트라 복사에 섞이지 않는다
    local first = not c.asked
    c.asked = true
    local row = first and 0 or vim.api.nvim_buf_line_count(c.buf) + 1
    local lines = { (label:gsub("\n.*", " …")), "", "", "답하는 중…" }
    if not first then table.insert(lines, 1, "") end
    set_lines(first and 0 or -1, -1, lines)
    vim.api.nvim_buf_set_extmark(c.buf, ns, row, 0, {
        line_hl_group = "QuickChatQuestion", virt_text = { { " 질문 ", "QuickChatQuestionTag" }, { " " } }, virt_text_pos = "inline",
    })
    vim.api.nvim_buf_set_extmark(c.buf, ns, row + 2, 0, { virt_text = { { " Claude ", "QuickChatBar" } }, virt_text_pos = "overlay" })
    scroll_to(row)

    c.proc = run_claude("ask", input, function(text, err)
        c.proc = nil
        if not vim.api.nvim_buf_is_valid(c.buf) then return end
        set_lines(row + 3, -1, vim.split(text or ("실패: " .. err), "\n"))
        if text then
            c.answer = text
            table.insert(c.history, { q = question, a = text })
        end
        scroll_to(row)
    end)
end

local function open_panel()
    local c = { history = {}, buf = vim.api.nvim_create_buf(false, true) }
    chat = c
    vim.bo[c.buf].bufhidden = "wipe"
    c.win = vim.api.nvim_open_win(c.buf, true, { split = "right", win = -1, width = math.floor(vim.o.columns * 0.4) })
    vim.bo[c.buf].filetype = "markdown"
    vim.bo[c.buf].modifiable = false
    local wo = vim.wo[c.win][0] -- [0]: 이 버퍼에만. 창에 다른 버퍼가 오면 원래 설정으로 돌아간다
    wo.wrap, wo.linebreak = true, true
    wo.number, wo.relativenumber = false, false
    wo.signcolumn, wo.foldcolumn = "no", "0"
    wo.winfixwidth, wo.winfixbuf = true, true
    wo.winbar = " QuickChat%=i 이어서 질문 · y 답 복사 · q 닫기 "
    wo.winhighlight = "WinBar:QuickChatBar,WinBarNC:QuickChatBar"

    local function map(key, fn, desc) vim.keymap.set("n", key, fn, { buffer = c.buf, nowait = true, desc = desc }) end
    map("q", function()
        if pcall(vim.api.nvim_win_close, c.win, true) then return end
        -- 마지막 남은 창이면 닫을 수 없으니 빈 버퍼로 바꾼다
        vim.wo[c.win].winfixbuf, vim.wo[c.win].winfixwidth = false, false
        vim.cmd.enew()
    end, "닫기")
    map("y", function()
        if not c.answer then return end
        vim.fn.setreg("+", c.answer)
        vim.notify("답을 복사했습니다.")
    end, "답 복사")
    map("i", function()
        if c.proc then return vim.notify("아직 답하는 중입니다.") end
        -- snacks가 입력할 때마다 창 옵션을 다시 넣으므로 색은 설정으로 넘긴다
        local wo = { winhighlight = "NormalFloat:SnacksInputNormal,FloatBorder:PopupClaude" }
        Snacks.input({ prompt = "이어서 질문", win = { wo = wo } }, function(q)
            if not q or vim.trim(q) == "" or not vim.api.nvim_buf_is_valid(c.buf) then return end
            local question = fill(q, c.selection, c.source)
            if question then send(q, question) end
        end)
    end, "이어서 질문")
    -- 닫으면 답하던 claude도 끝낸다
    vim.api.nvim_create_autocmd("BufWipeout", { buffer = c.buf, once = true, callback = function()
        if c.proc then c.proc:kill("sigterm") end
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
        parts = item("선택 영역 (" .. t.name .. ")", t.text) .. "\n" .. item("주변 줄", buf_text(t.buf, t.srow - 35, t.erow + 36))
    else
        -- ponytail: 큰 파일은 커서 앞뒤 1000줄만 보낸다
        parts = item(t.name ~= "" and t.name or "이름 없는 버퍼", buf_text(t.buf, t.srow - 1000, t.srow + 1001))
    end
    if chat and vim.api.nvim_buf_is_valid(chat.buf) then
        vim.api.nvim_set_current_win(chat.win)
    else
        open_panel()
    end
    chat.context = "<context>\n" .. parts .. "\n</context>"
    chat.selection, chat.source = t.text, t.buf -- 이어서 질문할 때 {selection}·{buffer}에 넣는다
    send(label, instruction)
end

function M.edit(t, instruction)
    if not vim.bo[t.buf].modifiable then return vim.notify("고칠 수 없는 버퍼입니다.", vim.log.levels.WARN) end
    -- 기다리는 동안 다른 곳을 고쳐도 자리를 놓치지 않게 extmark로 잡아 둔다
    local mark
    local function draw(row, col, end_row, end_col)
        mark = vim.api.nvim_buf_set_extmark(t.buf, ns, row, col, {
            id = mark, end_row = end_row, end_col = end_col, hl_group = "Visual",
            virt_text = { { " " .. Snacks.util.spinner() .. " ", "PopupClaude" }, { "AI 편집 중… ", "Comment" } }, virt_text_pos = "eol",
        })
    end
    draw(t.srow, t.scol, t.erow, t.ecol)
    local timer = vim.uv.new_timer()
    timer:start(80, 80, vim.schedule_wrap(function()
        if timer:is_closing() or not vim.api.nvim_buf_is_valid(t.buf) then return end
        local row, col, d = unpack(vim.api.nvim_buf_get_extmark_by_id(t.buf, ns, mark, { details = true }))
        if row then draw(row, col, d.end_row, d.end_col) end
    end))
    local input = ("<file>%s</file>\n<surrounding_context>\n%s\n</surrounding_context>\n<target>\n%s\n</target>\n<instruction>\n%s\n</instruction>")
        :format(t.name, buf_text(t.buf, t.srow - 15, t.erow + 16), t.text, instruction)
    run_claude("edit", input, function(text, err)
        timer:close()
        if not vim.api.nvim_buf_is_valid(t.buf) then return end
        local row, col, d = unpack(vim.api.nvim_buf_get_extmark_by_id(t.buf, ns, mark, { details = true }))
        vim.api.nvim_buf_del_extmark(t.buf, ns, mark)
        if not text then return vim.notify("QuickChat 실패: " .. err, vim.log.levels.ERROR) end
        text = M.unwrap(text, t.text)
        local now = table.concat(vim.api.nvim_buf_get_text(t.buf, row, col, d.end_row, d.end_col, {}), "\n")
        if now ~= t.text then
            vim.fn.setreg("+", text)
            return vim.notify("그 사이 원문이 바뀌어 적용하지 않고 결과를 클립보드에 넣었습니다.", vim.log.levels.WARN)
        end
        vim.api.nvim_buf_set_text(t.buf, row, col, d.end_row, d.end_col, vim.split(text, "\n"))
        vim.notify("편집을 적용했습니다. (u로 되돌리기)")
    end)
end

function M.open(mode)
    if mode == "ask" and busy() then return end
    local t = capture()
    if not t then return end
    local all = read_sections("snippets.md")

    local function run(s)
        local instruction = fill(s.prompt, t.text, t.buf)
        if not instruction then return end
        if (s.mode or mode) == "edit" then M.edit(t, instruction) else M.ask(t, s.name, instruction) end
    end
    local function direct(picker)
        local q = vim.trim(picker.input:get())
        picker:close()
        if q ~= "" then vim.schedule(function() run({ name = q, prompt = q }) end) end
    end

    Snacks.picker({
        title = mode == "edit" and "QuickChat 편집" or "QuickChat 질문",
        layout = { preset = "select" },
        live = true, -- 입력할 때마다 finder를 다시 불러 맨 아래에 "직접 지시" 줄을 붙인다
        finder = function(_, ctx)
            local q = vim.trim(ctx.filter.search)
            local hits = q == "" and all or vim.fn.matchfuzzy(all, q, { key = "name" })
            local items = vim.tbl_map(function(s)
                return { text = (s.mode == "edit" and "[편집] " or s.mode == "ask" and "[질문] " or "") .. s.name, snippet = s }
            end, hits)
            if q ~= "" then items[#items + 1] = { text = "직접 지시: " .. q, snippet = { name = q, prompt = q } } end
            return items
        end,
        format = "text",
        on_show = function(picker)
            for _, w in pairs(picker.layout.box_wins) do popup.paint(w.win, "PopupClaude") end
            popup.paint(picker.input.win.win, "PopupClaude")
        end,
        confirm = function(picker, it)
            picker:close()
            if it then vim.schedule(function() run(it.snippet) end) end
        end,
        actions = { direct = direct },
        win = { input = { keys = { ["<C-g>"] = { "direct", mode = { "i", "n" } } } } },
    })
end

vim.keymap.set({ "n", "x" }, "<leader>Aq", function() M.open("ask") end, { desc = "QuickChat 질문" })
vim.keymap.set({ "n", "x" }, "<leader>Ae", function() M.open("edit") end, { desc = "QuickChat 편집" })

return M
