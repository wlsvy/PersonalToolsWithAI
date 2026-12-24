-- 직접 정하는 색 모음: 팝업 테두리, QuickChat 패널, 마크다운 형광펜(<leader>vh)
local M = { marker = false }

-- 팝업 테두리·제목 색. 여기만 고치면 된다
local POPUP = {
    PopupClaude = "#D97757",    -- 주황: Claude (QuickChat 질문·편집)
    PopupTranslate = "#1E66F5", -- 파랑: 번역
}

local function apply()
    local light = vim.o.background == "light"
    local function hl(name, opts) vim.api.nvim_set_hl(0, name, opts) end
    for name, color in pairs(POPUP) do hl(name, { fg = color, bold = true }) end

    hl("QuickChatBar", { fg = "#FFFFFF", bg = POPUP.PopupClaude, bold = true })
    hl("QuickChatQuestionTag", { fg = "#FFFFFF", bg = "#1E66F5", bold = true })
    hl("QuickChatQuestion", { bg = light and "#DCE7FD" or "#26324D" })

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
