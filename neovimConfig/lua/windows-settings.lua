--windows-settings.lua

vim.o.shell = 'powershell'

-- Alt+Shift+hjkl 로 분할 창 이동 (Win 키 조합은 OS가 가로챔)
for _, dir in ipairs({ "h", "j", "k", "l" }) do
  vim.keymap.set({ "n", "i", "v", "t" }, "<A-S-" .. dir .. ">", "<Cmd>wincmd " .. dir .. "<CR>", { silent = true })
end

-- 창 크기 조절: Ctrl + 방향키 (Windows Terminal의 Alt+Shift+방향키와 겹치지 않음)
vim.keymap.set('n', '<C-Up>', '<C-w>+', { silent = true })
vim.keymap.set('n', '<C-Down>', '<C-w>-', { silent = true })
vim.keymap.set('n', '<C-Left>', '<C-w><', { silent = true })
vim.keymap.set('n', '<C-Right>', '<C-w>>', { silent = true })
