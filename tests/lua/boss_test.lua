local H = require('harness')

local function client(resources, answers)
  local S = { calls = {}, menus = {}, notes = {}, boss = {} }
  local e = H.new({ side = 'client', resources = resources, exports = {
    qbx_management = { AddBossMenuItem = function(item) S.boss.qbx = item end },
    ['qb-management'] = { AddBossMenuItem = function(item, id) S.boss.qb = { item, id } end },
  }, globals = { lib = {
    registerContext = function(m) S.menus[#S.menus + 1] = m end, showContext = function() end,
    inputDialog = function() return answers.input end, alertDialog = function() return answers.alert end,
  } } })
  e.Config = { Locale = 'en', Outfits = { nameLength = 30 }, BossUniforms = { command = 'bossuniforms' } }
  e.load('shared/locale.lua')
  e.Ped = { look = function() return { ['11'] = { '', 5, 0 } } end }
  e.Bridge = { names = { framework = 'qbox' }, onReady = function(fn) fn() end,
    ui = { call = function(n, ...) S.calls[#S.calls + 1] = { n, ... } if n == 'uniforms' then return answers.list end return true end, notify = function(k, key) S.notes[#S.notes + 1] = { k, key } end } }
  e.load('client/boss.lua')
  return e, S
end

H.test('boss: qbx_management and qb-management get a Job uniforms item, and the command opens the manager', function()
  local e, S = client({ qbx_management = 'started' }, { list = {} })
  H.eq({ S.boss.qbx.args.type, S.boss.qbx.title }, { 'job', 'Job uniforms' })
  S.boss.qbx.onSelect()
  H.eq(S.menus[1].options[1].title, 'Save what I wear as a uniform')
  local _, S2 = client({ ['qb-management'] = 'started' }, { list = {} })
  H.eq({ S2.boss.qb[1].params.event, S2.boss.qb[2] }, { 'purefx_wardrobe:bossUniforms', 'purefx_uniforms' })
  H.ok(e.commands.bossuniforms)
end)

H.test('boss: saving sends name, grade and the worn look; deleting asks first', function()
  local e, S = client({}, { list = { { id = 4, name = 'Night shift', minGrade = 2, model = 'm' } }, input = { 'Day shift', 1 }, alert = 'confirm' })
  e.fire('purefx_wardrobe:bossUniforms', '')
  local m = S.menus[1]
  H.eq(m.options[2].description, 'From grade 2, male')
  m.options[1].onSelect()
  H.eq(S.calls[2], { 'uniformSave', 'Day shift', 1, { ['11'] = { '', 5, 0 } } })
  S.menus[#S.menus].options[2].onSelect()
  H.eq(S.calls[4], { 'uniformDelete', 4 })
end)

H.test('boss: on WHIP nothing is hooked', function()
  local e, S = client({ qbx_management = 'started' }, { list = {} })
  H.ok(S.boss.qbx)
  local w = H.new({ side = 'client', resources = { qbx_management = 'started' }, exports = { qbx_management = { AddBossMenuItem = function() error('hooked') end } }, globals = { lib = {} } })
  w.Config = { Locale = 'en', Outfits = { nameLength = 30 }, BossUniforms = { command = 'bossuniforms' } }
  w.load('shared/locale.lua')
  w.Bridge = { names = { framework = 'whip' }, onReady = function(fn) fn() end, ui = {} }
  w.load('client/boss.lua')
  H.eq(w.commands.bossuniforms, nil)
end)
