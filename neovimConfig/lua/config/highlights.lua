-- 직접 정하는 색 모음: 팝업 테두리, QuickChat 패널, 마크다운 형광펜(<leader>vh)
local M = { marker = false }

-- 팝업 테두리·제목 색. 여기만 고치면 된다
local POPUP = {
    PopupClaude = "#D97757",    -- 주황: Claude (QuickChat 질문·편집)
    PopupAgy = "#2563EB",       -- 파랑: Antigravity (QuickChat 질문·편집)
    PopupTranslate = "#1E66F5", -- 파랑: 번역
}

local function apply()
    local light = vim.o.background == "light"
    local function hl(name, opts) vim.api.nvim_set_hl(0, name, opts) end
    for name, color in pairs(POPUP) do hl(name, { fg = color, bold = true }) end
    if not light then hl("PopupAgy", { fg = "#6EA8FF", bold = true }) end

    -- Pill 뱃지(…) 팔레트: 채도 낮은 연한 파스텔 바탕 + 원래 테두리/포인트 색 글자
    local claude     = light and POPUP.PopupClaude or "#F29B76"
    local claude_bg  = light and "#FCE8E1" or "#3E2A27"
    local agy        = light and POPUP.PopupAgy or "#6EA8FF"
    local agy_bg     = light and "#E1ECFF" or "#1E2B3E"
    local ask        = light and "#1E66F5" or "#89B4FA"
    local ask_bg     = light and "#D8E6FF" or "#263452"
    local edit       = light and "#8839EF" or "#CBA6F7"
    local edit_bg    = light and "#EFE3FD" or "#352A4D"
    local direct     = light and "#179299" or "#94E2D5"
    local direct_bg  = light and "#D7F2F2" or "#223B3D"
    local err        = light and "#D20F39" or "#F38BA8"
    local err_bg     = light and "#FCE0E6" or "#422632"
    local chip_bg    = light and "#E6E9EF" or "#313244"
    local chip_fg    = light and "#4C4F69" or "#CDD6F4"
    local q_bg       = light and "#F0F2F6" or "#252736"
    local bar_bg       = light and "#EAECEF" or "#181825"
    local tab_track_bg = light and "#CFD5E2" or "#11111B"
    local tab_bg       = light and "#E3E7F0" or "#212334"
    local tab_fg       = light and "#5C5F77" or "#9399B2"
    local tab_sel_bg   = light and "#E86F3A" or "#F28C5A"
    local tab_sel_fg   = light and "#FFFFFF" or "#181825"

    local function pill(name, bg, fg, outer_bg, no_bold)
        hl(name, { fg = fg, bg = bg, bold = not no_bold })
        hl(name .. "Cap", { fg = bg, bg = outer_bg })
    end

    pill("QuickChatClaude", claude_bg, claude)
    pill("QuickChatAgy", agy_bg, agy)
    pill("QuickChatAsk", ask_bg, ask)
    pill("QuickChatEdit", edit_bg, edit)
    pill("QuickChatDirect", direct_bg, direct)
    pill("QuickChatErr", err_bg, err)
    pill("QuickChatChip", chip_bg, chip_fg, nil, true)

    -- 질문 줄은 은은한 중성 톤 띠(q_bg)로 깔아 연한 파랑 '질문' 알약이 묻히지 않고 또렷이 보이게 한다
    hl("QuickChatQuestion", { fg = light and "#1E293B" or "#E2E8F0", bg = q_bg, bold = true })
    hl("QuickChatAskQCap", { fg = ask_bg, bg = q_bg })
    pill("QuickChatCtx", light and "#E1E5EE" or "#34374C", chip_fg, q_bg, true)
    hl("QuickChatQMeta", { fg = light and "#64748B" or "#94A3B8", bg = q_bg })

    -- 좌측 대화 그래프(statuscolumn) 및 부가 정보
    hl("QuickChatGraphSpine", { fg = ask, bold = true })
    hl("QuickChatGraphClaude", { fg = claude, bold = true })
    hl("QuickChatGraphAgy", { fg = agy, bold = true })
    hl("QuickChatGraphErr", { fg = err, bold = true })
    hl("QuickChatGraphIdle", { fg = light and "#9CA0B0" or "#6C7086" })
    hl("QuickChatMeta", { fg = light and "#7C7F93" or "#7F849C" })
    hl("QuickChatEditTarget", { bg = light and "#EFE4FD" or "#33264A" })

    -- 패널 상단 Winbar: 사선 브랜드 탭() + 상태 알약 + 단축키 강조
    hl("QuickChatBar", { fg = light and "#FFFFFF" or "#181825", bg = claude, bold = true })
    hl("QuickChatWinSlope", { fg = claude, bg = bar_bg })
    hl("QuickChatWinBar", { fg = light and "#5C5F77" or "#9399B2", bg = bar_bg })
    hl("QuickChatWinKey", { fg = claude, bg = bar_bg, bold = true })
    hl("QuickChatBarAgy", { fg = light and "#FFFFFF" or "#181825", bg = agy, bold = true })
    hl("QuickChatWinSlopeAgy", { fg = agy, bg = bar_bg })
    hl("QuickChatWinKeyAgy", { fg = agy, bg = bar_bg, bold = true })
    pill("QuickChatWinChip", light and "#DCE0E8" or "#313244", chip_fg, bar_bg)
    pill("QuickChatWinRun", ask_bg, ask, bar_bg)

    -- 상단 Neovim 탭바: 평행사변형 탭(비활성 연회색 / 활성 오렌지 바탕) + 수정 점(●)
    hl("TabLineFill", { fg = light and "#64748B" or "#6C7086", bg = tab_track_bg })
    pill("TabLine", tab_bg, tab_fg, tab_track_bg, true)
    hl("TabLineMod", { fg = claude, bg = tab_bg, bold = true })
    pill("TabLineSel", tab_sel_bg, tab_sel_fg, tab_track_bg)
    hl("TabLineSelMod", { fg = light and "#FFE875" or "#7F1D1D", bg = tab_sel_bg, bold = true })
    pill("TabLineMore", tab_bg, light and "#4C4F69" or "#CDD6F4", tab_track_bg)

    -- 형광펜: 원래 굵은 글씨 색에 배경만 더한다. 끄면 테마 기본값으로 돌아간다
    local bg = M.marker and (light and "#FFF176" or "#665C00") or nil
    if bg then
        local strong = vim.api.nvim_get_hl(0, { name = "@markup.strong", link = false })
        hl("@markup.strong.markdown_inline", { fg = strong.fg, bg = bg, bold = true })
    else
        hl("@markup.strong.markdown_inline", { link = "@markup.strong" })
    end
    -- <strong> 태그용. after/ftplugin/markdown.lua의 matchadd가 쓴다 (catppuccin latte Mauve)
    hl("MarkdownStrong", { fg = "#8839EF", bg = bg, bold = true })
end

-- 창의 테두리·제목을 group 색으로 바꾼다. 나머지 winhighlight는 그대로 둔다
function M.paint(win, group)
    local keep = vim.tbl_filter(function(p)
        return p ~= "" and not p:find("^FloatBorder:") and not p:find("^FloatTitle:")
    end, vim.split(vim.wo[win].winhighlight, ","))
    vim.list_extend(keep, { "FloatBorder:" .. group, "FloatTitle:" .. group })
    vim.wo[win].winhighlight = table.concat(keep, ",")
end

-- 테마를 바꾸면 하이라이트가 초기화되므로 다시 적용한다
vim.api.nvim_create_autocmd("ColorScheme", { group = vim.api.nvim_create_augroup("config_highlights", {}), callback = apply })
apply()

vim.keymap.set("n", "<leader>vh", function()
    M.marker = not M.marker
    apply()
    vim.notify("마크다운 형광펜 " .. (M.marker and "켬" or "끔"))
end, { desc = "마크다운 굵은 글씨 형광펜 켜기·끄기" })

return M
