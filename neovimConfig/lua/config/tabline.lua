-- 상단 알약(Pill) 탭바: 활성 탭은 파랑 알약(…)으로 강조하고 수정된 탭은 주황 점(●)을 찍는다.
--   - QuickChat·사이드바 등 이름 없는 보조 창에 커서가 가 있어도 탭의 실제 문서 이름을 유지한다.
--   - 기본 탭바처럼 앞을 잘라 "s.md y.md"만 남기지 않고 앞부분을 살려 줄이며, 탭이 화면보다 많으면 현재 탭 주변으로 스크롤(‹ N / M ›)한다.
local M = {}

local L_CAP, R_CAP = "\u{e0b6}", "\u{e0b4}" --  

-- 한글(2칸)과 영문(1칸)이 섞여도 화면 폭(max_cols)을 넘지 않게 뒤쪽을 줄인다
local function fit_width(s, max_cols)
    if vim.fn.strdisplaywidth(s) <= max_cols then return s end
    local out, w = "", 0
    for i = 0, vim.fn.strchars(s) - 1 do
        local ch = vim.fn.strcharpart(s, i, 1)
        local cw = vim.fn.strdisplaywidth(ch)
        if w + cw + 1 > max_cols then break end
        out, w = out .. ch, w + cw
    end
    return out .. "…"
end

local function esc(s) return (s:gsub("%%", "%%%%")) end

local function tab_info(tp, idx, cur_tp)
    local wins = vim.tbl_filter(function(w)
        return vim.api.nvim_win_get_config(w).relative == ""
    end, vim.api.nvim_tabpage_list_wins(tp))
    if #wins == 0 then wins = { vim.api.nvim_tabpage_get_win(tp) } end

    local focus_buf = vim.api.nvim_win_get_buf(vim.api.nvim_tabpage_get_win(tp))
    local rep_buf = focus_buf
    local function is_doc(b) return vim.bo[b].buftype == "" and vim.api.nvim_buf_get_name(b) ~= "" end
    if not is_doc(rep_buf) then
        for _, w in ipairs(wins) do
            local b = vim.api.nvim_win_get_buf(w)
            if is_doc(b) then rep_buf = b; break end
        end
    end

    local modified = false
    for _, w in ipairs(wins) do
        if vim.bo[vim.api.nvim_win_get_buf(w)].modified then modified = true; break end
    end

    local path = vim.api.nvim_buf_get_name(rep_buf)
    local name = path ~= "" and vim.fn.fnamemodify(path, ":t") or ""
    if name == "" and path ~= "" then name = vim.fn.fnamemodify(path, ":h:t") end
    if name == "" then
        local ft = vim.bo[rep_buf].filetype
        name = ft ~= "" and ("[" .. ft .. "]") or "[빈 문서]"
    end

    return {
        idx = idx,
        active = tp == cur_tp,
        name = name,
        wins = #wins,
        modified = modified,
    }
end

local function render_item(it, max_name_cols)
    local label = fit_width(it.name, it.active and 28 or max_name_cols)
    local win_tag = it.wins > 1 and (" ·" .. it.wins) or ""
    local mod_width = it.modified and 2 or 0
    if it.active then
        local text = (" %d %s%s"):format(it.idx, label, win_tag)
        local width = 1 + vim.fn.strdisplaywidth(text) + mod_width + 1 + 1 --  + text + mod + 공백 + 
        local mod = it.modified and "%#TabLineSelMod# ●%#TabLineSel#" or ""
        local str = ("%%%dT%%#TabLineSelCap#%s%%#TabLineSel#%s%s %%#TabLineSelCap#%s%%T"):format(
            it.idx, L_CAP, esc(text), mod, R_CAP
        )
        return str, width
    else
        local text = (" %s%s"):format(label, win_tag)
        local width = vim.fn.strdisplaywidth(text) + mod_width + 1
        local mod = it.modified and "%#TabLineMod# ●%#TabLine#" or ""
        local str = ("%%%dT%%#TabLine#%s%s %%T"):format(it.idx, esc(text), mod)
        return str, width
    end
end

function M.render()
    local tps = vim.api.nvim_list_tabpages()
    local cur_tp = vim.api.nvim_get_current_tabpage()
    local cur_idx = 1
    local tabs = {}
    for i, tp in ipairs(tps) do
        if tp == cur_tp then cur_idx = i end
        tabs[i] = tab_info(tp, i, cur_tp)
    end

    -- 탭 수에 맞춰 비활성 탭 이름 최대 폭을 20칸 → 최소 10칸까지 탄력 있게 줄인다
    local cols = vim.o.columns
    local max_inact = math.max(10, math.min(20, math.floor((cols - 6) / math.max(1, #tabs)) - 3))

    local strs, widths = {}, {}
    for i, it in ipairs(tabs) do
        strs[i], widths[i] = render_item(it, max_inact)
    end

    -- 앞 공백(1) + 좌우 넘침 알약 + 탭 본문(u) + 닫기 버튼(" ✕ ", 3칸) 총 화면 폭을 정확히 계산한다
    local function total_cols(l, r, u)
        local left_w = l > 1 and (7 + #tostring(l - 1)) or 0
        local right_w = r < #tabs and (7 + #tostring(#tabs - r)) or 0
        return 1 + left_w + u + right_w + 3
    end

    -- 현재 탭을 중심으로 좌우로 넓혀 화면에 들어가는 구간[L..R]을 고른다
    local L, R = cur_idx, cur_idx
    local used = widths[cur_idx]
    while L > 1 or R < #tabs do
        local grew = false
        if L > 1 then
            local cost = widths[L - 1] + 1
            if total_cols(L - 1, R, used + cost) <= cols then
                L, used, grew = L - 1, used + cost, true
            end
        end
        if R < #tabs then
            local cost = widths[R + 1] + 1
            if total_cols(L, R + 1, used + cost) <= cols then
                R, used, grew = R + 1, used + cost, true
            end
        end
        if not grew then break end
    end

    local out = { "%#TabLineFill# " }
    if L > 1 then
        out[#out + 1] = ("%%%dT%%#TabLineMoreCap#%s%%#TabLineMore# ‹ %d %%#TabLineMoreCap#%s%%T%%#TabLineFill# "):format(
            L - 1, L_CAP, L - 1, R_CAP
        )
    end
    for i = L, R do
        if i > L then
            -- 두 비활성 탭 사이는 얇은 세로 구분선(│), 활성 알약 옆은 한 칸 여백을 둔다
            out[#out + 1] = (tabs[i - 1].active or tabs[i].active) and "%#TabLineFill# " or "%#TabLineSep#│"
        end
        out[#out + 1] = strs[i]
    end
    if R < #tabs then
        out[#out + 1] = ("%%#TabLineFill# %%%dT%%#TabLineMoreCap#%s%%#TabLineMore# %d › %%#TabLineMoreCap#%s%%T"):format(
            R + 1, L_CAP, #tabs - R, R_CAP
        )
    end
    out[#out + 1] = "%#TabLineFill#%=%999X ✕ %X"
    return table.concat(out)
end

vim.o.showtabline = 2
vim.o.tabline = "%!v:lua.require('config.tabline').render()"

return M
