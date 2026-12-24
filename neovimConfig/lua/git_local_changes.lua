-- :GitLocalChanges  로컬 변경을 Staged changes(HEAD ↔ index) / Changes(index ↔ 작업 트리)로 나눠 새 탭에 보여 준다.
-- git diff 두 개(--cached, 기본)를 동시에 비동기로 한 번씩만 돌린다.
-- 컨텍스트를 파일 전체로 잡은 diff(-U)에서 변경 전/후 내용을 그대로 복원하므로, 파일을 열 때 git을 다시 부르지 않는다.
-- ponytail: untracked 파일·바이너리 내용은 보지 않고, 디렉토리 접기도 없다. 필요하면 그때 추가한다.

local GIT = { "git", "--no-optional-locks", "-c", "core.quotePath=false", "diff",
  "--no-color", "--no-ext-diff", "--no-renames", "-U99999999" }

local function parse(out)
  local files, f, in_hunk = {}, nil, false
  for line in vim.gsplit(out, "\n", { plain = true }) do
    if vim.startswith(line, "diff --git ") then
      f, in_hunk = { status = "M", old = {}, new = {} }, false
      files[#files + 1] = f
    elseif f and not in_hunk then
      if vim.startswith(line, "@@") then in_hunk = true
      elseif vim.startswith(line, "new file") then f.status = "A"
      elseif vim.startswith(line, "deleted file") then f.status = "D"
      elseif vim.startswith(line, "Binary files") then f.binary = true
      elseif vim.startswith(line, "--- a/") then f.path = line:sub(7)
      elseif vim.startswith(line, "+++ b/") then f.path = line:sub(7)
      end
    elseif f then
      local c, text = line:sub(1, 1), line:sub(2)
      if c == " " or c == "-" then f.old[#f.old + 1] = text end
      if c == " " or c == "+" then f.new[#f.new + 1] = text end
    end
  end
  for _, file in ipairs(files) do
    -- 내용 없이 모드만 바뀐 파일은 ---/+++ 줄이 없다.
    file.path = file.path or "(경로 없음)"
    if file.binary then file.old, file.new = { "(바이너리)" }, { "(바이너리)" } end
  end
  return files
end

local function build_tree(files)
  local root = { dirs = {}, files = {} }
  for _, f in ipairs(files) do
    local node, parts = root, vim.split(f.path, "/", { plain = true })
    for i = 1, #parts - 1 do
      node.dirs[parts[i]] = node.dirs[parts[i]] or { dirs = {}, files = {} }
      node = node.dirs[parts[i]]
    end
    node.files[#node.files + 1] = f
  end
  return root
end

local DIR_ICON = vim.fn.nr2char(0xf07b) -- nerd font folder

-- 목록 버퍼에 쓸 줄·하이라이트·줄→파일 매핑·접기 범위를 만든다.
-- 줄 모양: 맨 앞 2칸은 상태(M/A/D) 칸, 들여쓰기는 그 뒤부터 센다.
-- 색은 Diagnostic 그룹(어느 컬러스킴에도 있고 서로 색이 다르다)의 글자색을 빌린다.
-- 컬러스킴이 바뀌어도 맞도록 목록을 그릴 때마다 다시 정의한다.
local function define_highlights()
  local function def(name, from, bold)
    vim.api.nvim_set_hl(0, name, { fg = vim.api.nvim_get_hl(0, { name = from, link = false }).fg, bold = bold })
  end
  def("GitLocalChangesAdded", "DiagnosticOk")
  def("GitLocalChangesDeleted", "DiagnosticError")
  def("GitLocalChangesModified", "DiagnosticWarn")
  -- 섹션 제목: 디렉토리(Directory, 보통 파란색)와 겹치지 않는 색 + 굵게.
  def("GitLocalChangesStaged", "DiagnosticOk", true)
  def("GitLocalChangesChanges", "DiagnosticWarn", true)
end

local function render(sections)
  define_highlights()
  local has_icons, devicons = pcall(require, "nvim-web-devicons")
  local status_hl = { A = "GitLocalChangesAdded", D = "GitLocalChangesDeleted", M = "GitLocalChangesModified" }
  local lines, marks, line_file, folds = {}, {}, {}, {}

  local function add(text, hl_ranges)
    lines[#lines + 1] = text
    for _, r in ipairs(hl_ranges) do marks[#marks + 1] = { #lines - 1, r[1], r[2], r[3] } end
  end

  local function walk(node, depth)
    local indent = ("  "):rep(depth)
    local names = vim.tbl_keys(node.dirs)
    table.sort(names)
    for _, name in ipairs(names) do
      -- 파일 없이 하위 디렉토리 하나만 있으면 한 줄로 합친다 (a/b/c).
      local child = node.dirs[name]
      while #child.files == 0 and #vim.tbl_keys(child.dirs) == 1 do
        local only = next(child.dirs)
        name, child = name .. "/" .. only, child.dirs[only]
      end
      local prefix = "  " .. indent
      local text = prefix .. DIR_ICON .. " " .. name
      add(text, { { #prefix, #text, "Directory" } })
      local start = #lines
      walk(child, depth + 1)
      folds[#folds + 1] = { start, #lines }
    end
    table.sort(node.files, function(a, b) return a.path < b.path end)
    for _, f in ipairs(node.files) do
      local name = vim.fs.basename(f.path)
      local icon, icon_hl = "", nil
      if has_icons then icon, icon_hl = devicons.get_icon(name, vim.fn.fnamemodify(name, ":e"), { default = true }) end
      local prefix = f.status .. " " .. indent
      add(prefix .. icon .. " " .. name, {
        { 0, 1, status_hl[f.status] },
        icon_hl and { #prefix, #prefix + #icon, icon_hl } or nil,
      })
      line_file[#lines] = f
    end
  end

  for _, s in ipairs(sections) do
    if #s.files > 0 then
      local title = ("%s (%d)"):format(s.title, #s.files)
      add(title, { { 0, #title, s.hl } })
      local start = #lines
      walk(build_tree(s.files), 0)
      folds[#folds + 1] = { start, #lines }
    end
  end
  return lines, marks, line_file, folds
end

-- first: 처음에 열 파일. 없으면 목록의 첫 파일.
local function show(sections, first)
  vim.cmd("tabnew")
  local list_win, list_buf = vim.api.nvim_get_current_win(), vim.api.nvim_get_current_buf()
  vim.cmd("rightbelow vnew")
  local old_win = vim.api.nvim_get_current_win()
  vim.cmd("rightbelow vnew")
  local new_win = vim.api.nvim_get_current_win()

  local lines, marks, line_file, folds = render(sections)
  vim.api.nvim_buf_set_lines(list_buf, 0, -1, false, lines)
  local ns = vim.api.nvim_create_namespace("git_local_changes")
  for _, m in ipairs(marks) do
    vim.api.nvim_buf_set_extmark(list_buf, ns, m[1], m[2], { end_col = m[3], hl_group = m[4] })
  end
  vim.bo[list_buf].buftype, vim.bo[list_buf].bufhidden, vim.bo[list_buf].modifiable = "nofile", "wipe", false
  vim.wo[list_win].number, vim.wo[list_win].relativenumber, vim.wo[list_win].cursorline = false, false, true
  vim.api.nvim_win_set_width(list_win, 40)
  vim.api.nvim_win_set_width(old_win, math.floor((vim.o.columns - 40) / 2))

  -- 지금 열린 파일 줄은 배경색(Visual)으로 표시한다. 커서 줄(CursorLine)과 구분된다.
  local file_line, cur_ns = {}, vim.api.nvim_create_namespace("git_local_changes_current")
  for lnum, f in pairs(line_file) do file_line[f] = lnum end

  local function open(f)
    vim.api.nvim_buf_clear_namespace(list_buf, cur_ns, 0, -1)
    vim.api.nvim_buf_set_extmark(list_buf, cur_ns, file_line[f] - 1, 0, { line_hl_group = "Visual" })
    for _, side in ipairs({ { old_win, f.old, f.labels[1] }, { new_win, f.new, f.labels[2] } }) do
      local buf = vim.api.nvim_create_buf(false, true)
      vim.api.nvim_buf_set_lines(buf, 0, -1, false, side[2])
      vim.bo[buf].bufhidden, vim.bo[buf].modifiable = "wipe", false
      -- filetype 대신 syntax만 켠다. FileType 이벤트를 안 일으켜서 LSP가 붙지 않는다.
      vim.bo[buf].syntax = vim.filetype.match({ filename = f.path }) or ""
      vim.api.nvim_win_set_buf(side[1], buf)
      vim.wo[side[1]].winbar = side[3] .. ": " .. f.path
      vim.api.nvim_win_call(side[1], function() vim.cmd("diffthis") end)
    end
  end

  -- 섹션·디렉토리 줄마다 수동 fold를 만든다. za/zo/zc/zR/zM이 그대로 동작한다.
  -- foldtext를 비우면 접힌 줄도 원래 줄(하이라이트 포함)로 보인다.
  vim.api.nvim_set_current_win(list_win)
  local wo = vim.wo[list_win]
  wo.foldmethod, wo.foldtext, wo.foldenable, wo.fillchars = "manual", "", true, "fold: "
  local is_fold_start = {}
  for _, r in ipairs(folds) do
    vim.cmd(("%d,%dfold"):format(r[1], r[2]))
    is_fold_start[r[1]] = true
  end
  vim.cmd("normal! zR")

  -- 파일 줄은 diff를 열고, 섹션·디렉토리 줄은 접기/펼치기를 토글한다.
  local function activate()
    local lnum = vim.api.nvim_win_get_cursor(0)[1]
    if line_file[lnum] then
      open(line_file[lnum])
    elseif is_fold_start[lnum] then
      vim.cmd("normal! za")
    end
  end
  vim.keymap.set("n", "<CR>", activate, { buffer = list_buf })
  -- 클릭(LeftMouse)으로 커서가 옮겨진 뒤, 버튼을 뗄 때 실행한다. 드래그 선택은 비주얼 모드라 걸리지 않는다.
  vim.keymap.set("n", "<LeftRelease>", activate, { buffer = list_buf })
  -- 같은 스냅샷(git 재실행 없음)으로 새 탭을 열고 커서 줄의 파일을 띄운다. 탭마다 다른 파일을 볼 수 있다.
  vim.keymap.set("n", "t", function()
    show(sections, line_file[vim.api.nvim_win_get_cursor(0)[1]])
  end, { buffer = list_buf })

  for lnum = 1, #lines do
    if line_file[lnum] and (not first or line_file[lnum] == first) then
      vim.api.nvim_win_set_cursor(list_win, { lnum, 0 })
      open(line_file[lnum])
      break
    end
  end
end

local function snapshot()
  local started = vim.uv.hrtime()
  vim.notify("GitLocalChanges: git diff 실행 중")
  local sections = {
    { title = "Staged changes", hl = "GitLocalChangesStaged", args = { "--cached" }, labels = { "HEAD", "Index" } },
    { title = "Changes", hl = "GitLocalChangesChanges", args = {}, labels = { "Index", "Working tree" } },
  }
  local pending = #sections
  for _, s in ipairs(sections) do
    vim.system(vim.list_extend(vim.deepcopy(GIT), s.args), { text = true }, function(res)
      vim.schedule(function()
        s.res, pending = res, pending - 1
        if pending > 0 then return end
        local total = 0
        for _, sec in ipairs(sections) do
          if sec.res.code ~= 0 then
            return vim.notify("GitLocalChanges 실패\n" .. sec.res.stderr, vim.log.levels.ERROR)
          end
          sec.files = parse(sec.res.stdout)
          for _, f in ipairs(sec.files) do f.labels = sec.labels end
          total = total + #sec.files
        end
        if total == 0 then return vim.notify("GitLocalChanges: 변경 없음") end
        show(sections)
        vim.notify(("GitLocalChanges: %d개 완료 (%.1fs)"):format(total, (vim.uv.hrtime() - started) / 1e9))
      end)
    end)
  end
end

vim.api.nvim_create_user_command("GitLocalChanges", snapshot, {})
