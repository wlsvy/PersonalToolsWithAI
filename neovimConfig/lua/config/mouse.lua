-- 마우스 설정
vim.o.mouse = "a"
vim.o.mousemodel = "popup_setpos" -- 우클릭: 커서 이동 후 PopUp 메뉴
vim.o.mousescroll = "ver:3,hor:6"

-- PopUp 메뉴 항목 추가
--amenu와 anoremenu의 차이
-- - amenu는 모든 모드용 메뉴예요. 오른쪽 명령에 매핑이 적용(remap)돼요.
-- - anoremenu는 모든 모드용 메뉴인데, 매핑이 적용되지 않아요. 매핑의 map과 noremap 관계와 같아요.
-- - 앞의 a는 all modes(normal, visual, insert 등)를 뜻해요. vmenu는 visual 모드 전용이에요.
vim.cmd([[
  aunmenu PopUp.How-to\ disable\ mouse
  aunmenu PopUp.-1-
  amenu PopUp.Rename          <Cmd>lua vim.lsp.buf.rename()<CR>
  amenu PopUp.References      <Cmd>lua vim.lsp.buf.references()<CR>
  amenu PopUp.Code\ Action    <Cmd>lua vim.lsp.buf.code_action()<CR>
  vmenu PopUp.Copy\ with\ Path :CopyWithPath<CR>
]])
