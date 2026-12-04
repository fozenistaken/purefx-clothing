local RES = GetCurrentResourceName()
local MENU = 'purefx_uniforms'

local open

local function refused(why, ...) Bridge.ui.notify('error', why or 'failed', ...) end

local function add()
  local input = lib.inputDialog(L('boss_add'), {
    { type = 'input', label = L('boss_name'), required = true, max = Config.Outfits.nameLength },
    { type = 'number', label = L('boss_grade'), default = 0, min = 0, max = 1000 },
  })
  if not input then return open() end
  local ok, why, extra = Bridge.ui.call('uniformSave', input[1], input[2] or 0, Ped.look())
  if ok then Bridge.ui.notify('success', 'boss_saved', input[1]) else refused(why, extra) end
  open()
end

local function remove(u)
  if lib.alertDialog({ header = L('ui_delete_title'), content = L('ui_delete_text', u.name), centered = true, cancel = true }) == 'confirm' then
    local ok, why = Bridge.ui.call('uniformDelete', u.id)
    if not ok then refused(why) end
  end
  open()
end

open = function()
  local list, why = Bridge.ui.call('uniforms')
  if type(list) ~= 'table' then return refused(why) end
  local options = { { title = L('boss_add'), icon = 'plus', onSelect = add } }
  for _, u in ipairs(list) do
    options[#options + 1] = { title = u.name, description = L('boss_line', u.minGrade, L(u.model == 'f' and 'boss_female' or 'boss_male')), icon = 'shirt', onSelect = function() remove(u) end }
  end
  lib.registerContext({ id = MENU, title = L('boss_title'), options = options })
  lib.showContext(MENU)
end

AddEventHandler(RES .. ':bossUniforms', function() open() end)

Bridge.onReady(function()
  if Bridge.names.framework == 'whip' then return end
  RegisterCommand(Config.BossUniforms.command, function() open() end, false)
  if GetResourceState('qbx_management') == 'started' then
    exports.qbx_management:AddBossMenuItem({ title = L('boss_title'), description = L('boss_help'), icon = 'shirt', onSelect = open, args = { type = 'job' } })
  elseif GetResourceState('qb-management') == 'started' then
    exports['qb-management']:AddBossMenuItem({ header = L('boss_title'), txt = L('boss_help'), icon = 'fa-solid fa-shirt', params = { event = RES .. ':bossUniforms' } }, MENU)
  end
end)
