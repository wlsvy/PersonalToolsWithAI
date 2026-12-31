-- init.lua

-- Basic settings
vim.o.number = true -- Enable line numbers
vim.o.relativenumber = true -- Enable relative line numbers
vim.o.tabstop = 4 -- Number of spaces a tab represents
vim.o.shiftwidth = 4 -- Number of spaces for each indentation
vim.o.expandtab = true -- Convert tabs to spaces
vim.o.smartindent = true -- Automatically indent new lines
vim.o.wrap = false -- Disable line wrapping
vim.o.cursorline = true -- Highlight the current line
vim.o.termguicolors = true -- Enable 24-bit RGB colors
vim.o.ignorecase = true
vim.o.smartcase = true -- 패턴에 대문자가 포함되어 있다면 대소문자 구분
vim.o.encoding = 'utf-8'
vim.o.incsearch = true
vim.o.hlsearch = true
vim.opt.guicursor = "n-v-c-sm:block,i-ci:ver30-iCursor-blinkwait300-blinkon200-blinkoff150,r-cr-o:hor20" 

-- Syntax highlighting and filetype plugins
vim.cmd("syntax enable")
vim.cmd("filetype plugin indent on")

-- Leader key
vim.g.mapleader = " " -- Space as the leader key

-- Insert 모드에서 Ctrl + (h|j|k|l)가 노멀 모드에서 화살표 키와 동일하게 동작하도록 설정
vim.api.nvim_set_keymap('i', '<C-h>', '<Left>', {noremap = true, silent = true})
vim.api.nvim_set_keymap('i', '<C-j>', '<Down>', {noremap = true, silent = true})
vim.api.nvim_set_keymap('i', '<C-k>', '<Up>', {noremap = true, silent = true})
vim.api.nvim_set_keymap('i', '<C-l>', '<Right>', {noremap = true, silent = true})

-- <C-b> (Backward)를 단어 단위 '뒤로' 이동으로 설정
-- <C-f> (Forward)를 단어 단위 '앞으로' 이동으로 설정
vim.api.nvim_set_keymap('i', '<C-b>', '<C-Left>', {noremap = true, silent = true})
vim.api.nvim_set_keymap('i', '<C-f>', '<C-Right>', {noremap = true, silent = true})

-- Insert/Normal/Visual 모드에서 Alt + j/k를 사용하여 라인을 아래/위로 이동시키기
vim.api.nvim_set_keymap('i', '<A-j>', '<Esc>:m .+1<CR>gi', { noremap = true, silent = true })
vim.api.nvim_set_keymap('i', '<A-k>', '<Esc>:m .-2<CR>gi', { noremap = true, silent = true })
vim.api.nvim_set_keymap('n', '<A-j>', ':m .+1<CR>', { noremap = true, silent = true })
vim.api.nvim_set_keymap('n', '<A-k>', ':m .-2<CR>', { noremap = true, silent = true })
vim.api.nvim_set_keymap('v', '<A-j>', ":m '>+1<CR>gv=gv", { noremap = true, silent = true })
vim.api.nvim_set_keymap('v', '<A-k>', ":m '<-2<CR>gv=gv", { noremap = true, silent = true })

-- Insert/Normal/Visual 모드에서 Leader + y/p 로 시스템 클립보드에 복사/붙여넣기
-- vim.api.nvim_set_keymap('i', '<A-c>', '<Esc>V"+ygi', { noremap = true, silent = true }) -- 라인 전체 복사
vim.api.nvim_set_keymap('n', '<leader>y', '"+y', { noremap = true, silent = true })
vim.api.nvim_set_keymap('n', '<leader>p', '"+p', { noremap = true, silent = true })
vim.api.nvim_set_keymap('v', '<leader>y', '"+y', { noremap = true, silent = true })
vim.api.nvim_set_keymap('v', '<leader>p', '"+p', { noremap = true, silent = true })

-- terminal
vim.api.nvim_set_keymap('t', '<ESC>', "<C-\\><C-n>", { noremap = true, silent = true }) 

-- win border

-- floating window 기본 보더 설정
vim.api.nvim_set_hl(0, "floatborder", { fg = "#ffffff", bg = "none" })

-- 윈도우 분할선 하이라이트 설정
vim.api.nvim_set_hl(0, "WinSeparator", { fg = "#444444", bg = "NONE" })

-- 상태라인과 윈도우 간 여백 효과
vim.o.laststatus = 3 -- 글로벌 상태라인 사용
vim.o.cmdheight = 1

-- 윈도우 패딩 효과 (사이드바 여백)
vim.o.numberwidth = 4 -- 라인 번호 영역 너비
vim.o.signcolumn = "yes:2" -- 사인 컬럼 고정 표시 (2칸)
vim.o.foldcolumn = "1" -- 폴드 컬럼 표시

-- 커서 주변 여백 (스크롤 오프셋)
-- vim.o.scrolloff = 8 -- 세로 여백
-- vim.o.sidescrolloff = 8 -- 가로 여백

-- text wrap toggle
function ToggleTextWrap() -- 텍스트 줄 바꿈 토글하는 함수 정의
    vim.o.wrap = not vim.o.wrap
    vim.o.linebreak = vim.o.wrap   -- 단어 경계에서 접기
    vim.o.breakindent = vim.o.wrap -- 접힌 줄도 들여쓰기 유지
    print("Text wrap " .. (vim.o.wrap and "enabled" or "disabled"))
end
-- macroni의 :ToggleTextWrap용. visual 모드에서 붙는 '<,'> 범위를 받으려고 range = true
vim.api.nvim_create_user_command('ToggleTextWrap', ToggleTextWrap, { range = true })
vim.keymap.set('n', '<leader>vw', ToggleTextWrap, { silent = true })

function ToggleLineNumbers()
    vim.wo.number = not vim.wo.number
    vim.wo.relativenumber = vim.wo.number
end
vim.api.nvim_create_user_command('ToggleLineNumbers', ToggleLineNumbers, {})
vim.keymap.set('n', '<leader>vn', ToggleLineNumbers, { desc = 'Toggle line numbers', silent = true })

-- 숫자 없이 누르면 화면 줄(gj/gk), 숫자를 붙이면 실제 줄(5j 등) 단위로 이동. wrap이 꺼져 있으면 둘이 같음
vim.keymap.set({'n','x'}, 'j', "v:count == 0 ? 'gj' : 'j'", { expr = true })
vim.keymap.set({'n','x'}, 'k', "v:count == 0 ? 'gk' : 'k'", { expr = true })

-- 'lazy.nvim' 설치 및 경로 설정
local lazypath = vim.fn.stdpath("data") .. "/lazy/lazy.nvim"
if not vim.loop.fs_stat(lazypath) then
    vim.fn.system({
        "clone",
        "--filter=blob:none",
        "https://github.com/folke/lazy.nvim.git",
        "--branch=stable", -- latest stable release
        lazypath,
    })
end
vim.opt.rtp:prepend(lazypath)

-- 플러그인 설정
require("lazy").setup({

    { import = "plugins" },

})

require("git_local_changes")
require("config.highlights")
require("config.tabline")
require("config.translate")
require("config.quick_chat")

local is_windows = vim.loop.os_uname().sysname == "Windows_NT"
local is_macos = vim.fn.has("macunix") == 1

if is_windows then -- Windows 특정 설정
    require('windows-settings')

    require('marbles.marbles').setup({
        openssl_path = "C:\\Program Files\\OpenSSL-Win64\\bin\\openssl.exe"
    })

    print("windows Os Recognized...")
elseif is_macos then -- macOS 특정 설정
    require('macos-settings')

    require('marbles.marbles').setup({
        openssl_path = '/opt/homebrew/opt/openssl/bin/openssl'
    })

    print("mac OS Recognized...")
else
    print("any predefined os found...")
end
