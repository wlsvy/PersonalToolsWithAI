-- <leader>At: 선택 범위(없으면 커서 밑 단어)를 번역해 커서 옆 창에 띄운다.
-- 커서를 움직이면 닫힌다. 한 번 더 누르면 창 안으로 들어가 복사할 수 있다(q로 닫기).
-- Google 번역의 크롬 확장용 주소(키 없음, 비공식). PersonalToolsWithAI의 rss desk·웹 확장과 같은 방식이다.
local M = {}

local URL = "https://clients5.google.com/translate_a/single?client=dict-chrome-ex&sl=auto&tl=ko&dt=t&dt=bd&ie=UTF-8&oe=UTF-8"
local cache = {}

-- [[["번역","원문",…],…], [["noun",["뜻",…],…],…] | null, …] → 번역문, 그 아래 "noun  뜻 · 뜻" 줄
function M.format(json)
    local root = vim.json.decode(json, { luanil = { object = true, array = true } })
    local text = {}
    for _, seg in ipairs(root[1]) do
        text[#text + 1] = seg[1] or ""
    end
    local lines = vim.split(vim.trim(table.concat(text)), "\n")
    for _, pos in ipairs(root[2] or {}) do
        lines[#lines + 1] = pos[1] .. "  " .. table.concat(vim.list_slice(pos[2], 1, 5), " · ")
    end
    return lines
end

function M.fetch(text, cb)
    if cache[text] then return cb(cache[text]) end
    -- 본문은 stdin으로: 긴 선택도 명령줄 길이 제한에 걸리지 않는다
    vim.system({ "curl", "-sS", "--fail", "--max-time", "15", "--data-urlencode", "q@-", URL }, { stdin = text }, vim.schedule_wrap(function(r)
        local ok, lines = pcall(M.format, r.stdout)
        if r.code ~= 0 or not ok then
            return vim.notify("번역 실패: " .. (r.code ~= 0 and vim.trim(r.stderr) or "응답을 읽지 못했습니다"), vim.log.levels.ERROR)
        end
        cache[text] = lines
        cb(lines)
    end))
end

local function show(lines)
    local _, win = vim.lsp.util.open_floating_preview(lines, "", {
        border = "rounded", max_width = 80, wrap = true, focus_id = "translate",
    })
    if win then require("config.highlights").paint(win, "PopupTranslate") end
end

function M.run()
    local text
    if vim.fn.mode():find("[vV\22]") then
        text = table.concat(vim.fn.getregion(vim.fn.getpos("v"), vim.fn.getpos("."), { type = vim.fn.mode() }), "\n")
        vim.cmd.normal({ "\27", bang = true })
    else
        text = vim.fn.expand("<cword>")
    end
    text = vim.trim(text)
    if text == "" then return end
    local buf, pos = vim.api.nvim_get_current_buf(), vim.fn.getpos(".")
    M.fetch(text, vim.schedule_wrap(function(lines)
        -- 기다리는 사이 커서를 옮겼으면 띄우지 않는다
        if buf == vim.api.nvim_get_current_buf() and vim.deep_equal(pos, vim.fn.getpos(".")) then show(lines) end
    end))
end

vim.keymap.set({ "n", "x" }, "<leader>At", M.run, { desc = "번역 (선택 범위 · 커서 밑 단어)" })

return M
