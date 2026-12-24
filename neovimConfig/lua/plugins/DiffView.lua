-- [sindrets/diffview.nvim: Single tabpage interface for easily cycling through diffs for all modified files for any git rev.](https://github.com/sindrets/diffview.nvim)

-- :DiffviewPreload        현재 diffview의 모든 파일 diff를 미리 메모리(버퍼)에 올린다.
-- :'<,'>DiffviewPreload   파일 패널에서 선택한 줄의 파일만 올린다.
-- diffview는 한 번 만든 버퍼를 재사용하므로, 미리 만들어 두면 파일을 열 때 git을 다시 부르지 않는다.
local function preload(opts)
  local async = require("diffview.async")
  local RevType = require("diffview.vcs.rev").RevType
  local Semaphore = require("diffview.control").Semaphore

  local view = require("diffview.lib").get_current_view()
  local panel = view and view.panel
  if not (panel and panel.ordered_file_list) then
    return vim.notify("DiffviewPreload: DiffviewOpen 탭에서 실행하세요", vim.log.levels.WARN)
  end

  local entries = {}
  if opts.range > 0 then
    for line = opts.line1, opts.line2 do
      local comp = panel.components.comp:get_comp_on_line(line)
      if comp and comp.name == "file" then entries[#entries + 1] = comp.context end
    end
  else
    entries = panel:ordered_file_list()
  end

  local queue = {}
  for _, entry in ipairs(entries) do
    for _, f in ipairs(entry.layout:files()) do
      -- numstat 숫자가 있으면 텍스트 파일이다. 파일마다 동기로 도는 `git grep` 바이너리 검사를 건너뛴다.
      if entry.stats and f.binary == nil then f.binary = false end
      -- 작업 트리 쪽은 디스크에서 읽으므로 git 호출이 없다. 미리 열지 않는다.
      if f.rev.type ~= RevType.LOCAL and not f:is_valid() then queue[#queue + 1] = f end
    end
  end

  if #queue == 0 then return vim.notify("DiffviewPreload: 이미 모두 로드됨") end

  -- ponytail: 파일마다 git show 프로세스 1개(동시 8개). 수백 개 이상에서 느리면 `git cat-file --batch` 한 프로세스로 바꾼다.
  local sem = Semaphore(8)
  local done, failed, started = 0, 0, vim.uv.hrtime()
  vim.notify(("DiffviewPreload: %d개 로드 시작"):format(#queue))

  for _, f in ipairs(queue) do
    async.void(function()
      local permit = async.await(sem:acquire())
      local ok = async.pawait(f.create_buffer, f)
      permit:forget()
      done = done + 1
      if not ok then failed = failed + 1 end
      if done == #queue then
        vim.schedule(function()
          vim.notify(("DiffviewPreload: %d개 완료 (실패 %d, %.1fs)"):format(
            done, failed, (vim.uv.hrtime() - started) / 1e9))
        end)
      end
    end)()
  end
end

-- diffview의 stage(`git add`)/unstage(`git reset`)는 동기 실행이라 끝날 때까지 nvim이 멈춘다.
-- 백그라운드로 돌리고 바로 성공을 돌려준 뒤, 끝나면 파일 목록을 새로 고친다.
-- 동시에 돌면 index.lock이 충돌하므로 한 줄로 세워 순서대로 실행한다.
-- ponytail: 연달아 누른 stage도 1건씩 실행. 느리면 대기열의 같은 명령을 경로만 합쳐 한 번에 돌린다.
local function async_stage()
  local GitAdapter = require("diffview.vcs.adapters.git").GitAdapter
  local config = require("diffview.config")
  local queue, running = {}, false

  local function run_next()
    local job = table.remove(queue, 1)
    if not job then
      running = false
      return
    end
    running = true
    vim.system(job.cmd, { cwd = job.cwd, text = true }, function(res)
      vim.schedule(function()
        if res.code ~= 0 then
          vim.notify(("git %s 실패\n%s"):format(job.verb, res.stderr), vim.log.levels.ERROR)
        end
        local view = require("diffview.lib").get_current_view()
        if view and view.update_files then view:update_files() end
        run_next()
      end)
    end)
  end

  local function enqueue(adapter, verb, paths)
    paths = paths or {}
    local cmd = vim.list_extend(vim.deepcopy(config.get_config().git_cmd), { verb, "--" })
    queue[#queue + 1] = { cmd = vim.list_extend(cmd, paths), cwd = adapter.ctx.toplevel, verb = verb }
    if not running then run_next() end
    return true
  end

  function GitAdapter:add_files(paths) return enqueue(self, "add", paths) end
  function GitAdapter:reset_files(paths) return enqueue(self, "reset", paths) end
end

return {
  "sindrets/diffview.nvim",
  config = function()
    require("diffview").setup({
      -- 목록 새로 고침용 `git status`가 index.lock을 잡으면 백그라운드 `git add`가 실패한다. 잠금을 잡지 않게 한다.
      git_cmd = { "git", "--no-optional-locks" },
    })
    async_stage()
    vim.api.nvim_create_user_command("DiffviewPreload", preload, { range = true })

    -- 파일 로드(git show)를 기다리는 사이 창이 닫히면, diffview가 죽은 창 id로 sync_scroll을 불러 에러가 난다.
    -- 레이아웃의 창이 모두 살아 있을 때만 실행한다.
    local Layout = require("diffview.scene.layout").Layout
    local sync_scroll = Layout.sync_scroll
    function Layout:sync_scroll()
      if self:is_valid() then return sync_scroll(self) end
    end

    -- 수정된 줄(DiffChange)·바뀐 글자(DiffText) 파란색을 진하게. 컬러스킴이 바뀌면 초기화되므로 다시 적용한다.
    -- ponytail: 밝은 배경 전용 색. 어두운 테마를 쓰게 되면 dark용 색을 따로 둔다.
    local function diff_colors()
      if vim.o.background ~= "light" then return end
      vim.api.nvim_set_hl(0, "DiffChange", { bg = "#b3d7ff" })
      vim.api.nvim_set_hl(0, "DiffText", { bg = "#6aaeff", bold = true })
    end
    diff_colors()
    vim.api.nvim_create_autocmd("ColorScheme", { callback = diff_colors })
    vim.api.nvim_create_autocmd("OptionSet", { pattern = "background", callback = diff_colors })
  end,
}
