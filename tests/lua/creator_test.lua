local H = require('harness')

local MALE = H.joaat('mp_m_freemode_01')

local function head(e)
  local h = { headBlend = { shapeFirst = 25, shapeSecond = 13, shapeThird = 0, skinFirst = 25, skinSecond = 13, skinThird = 0, shapeMix = 0.5, skinMix = 0.5, thirdMix = 0 },
    faceFeatures = {}, headOverlays = {}, hair = { style = 4, texture = 0, color = 1, highlight = 2 }, eyeColor = 3 }
  for _, k in ipairs(e.Look.FEATURES) do h.faceFeatures[k] = 0 end
  for _, k in ipairs(e.Look.OVERLAYS) do h.headOverlays[k] = { style = 0, opacity = 0, color = 0, secondColor = 0 } end
  h.faceFeatures.jawBoneWidth = 0.3
  return h
end

local function server(framework, opts)
  opts = opts or {}
  local log, registered, commands = {}, {}, {}
  local function q(kind)
    return { await = function(sql, v) log[#log + 1] = { kind, sql, v } local r = (opts.db or {})[kind] if type(r) == 'function' then return r(sql, v) end return r end }
  end
  local core = opts.core or {}
  local e = H.new({ globals = {
    MySQL = { single = q('single'), update = q('update'), insert = q('insert') },
    Whip = { core = setmetatable({}, { __index = function(_, n) return function(_, ...) return core[n](...) end end }) },
    GetPlayerPed = function(src) return src end,
    GetEntityModel = function(p) return p == 99 and 1 or MALE end,
  } })
  e.Config = { Locale = 'en' }
  e.load('shared/locale.lua')
  e.load('shared/look.lua')
  e.Bridge = {
    names = { framework = framework, creator = opts.creator or 'purefx' },
    onReady = function(fn) fn() end,
    framework = { getCharId = function(src) return src and ('C' .. src) or nil end, isAdmin = function(src) return src == 9 end, getName = function() return 'Dee Novak' end },
    ui = { register = function(n, o, fn) registered[n] = { o, fn } end, command = function(n, o, fn) commands[n] = fn end, notify = function() end },
  }
  e.Starter = { needed = function(src) return src == 5 end }
  e.Audit = { add = function(...) log[#log + 1] = { 'audit', ... } end, admin = function() return 'admin' end, person = function() return 'p' end }
  e.load('server/looks.lua')
  return e, log, registered, commands
end

H.test('looks: nobody may save a free face unless the creator is due or an admin opened it', function()
  local e, log, reg = server('qbox')
  local save = reg.lookSave[2]
  H.eq({ save(1, head(e)) }, { false, 'done' })
  H.eq(#log, 0)
  e.Bridge.names.creator = 'whip'
  H.eq({ save(5, head(e)) }, { false, 'done' })
end)

H.test('looks: a new character on Qbox gets a playerskins row; an old row keeps its clothes', function()
  local saved
  local e, log, reg = server('qbox', { db = { single = nil, insert = function(_, v) saved = v return 1 end } })
  H.eq({ reg.lookSave[2](5, head(e)) }, { true })
  H.eq({ saved[1], saved[2] }, { 'C5', 'mp_m_freemode_01' })
  H.eq(e.json.decode(saved[3]).faceFeatures.jawBoneWidth, 0.3)
  local row = { id = 7, skin = e.json.encode({ model = 'mp_m_freemode_01', components = { { component_id = 11, drawable = 9 } }, hair = { style = 1, fade = 'x' } }) }
  local put
  e, log, reg = server('qbox', { db = { single = row, update = function(_, v) put = v return 1 end } })
  H.eq({ reg.lookSave[2](5, head(e)) }, { true })
  local skin = e.json.decode(put[1])
  H.eq({ put[2], skin.components[1].drawable, skin.hair.style, skin.hair.fade, skin.eyeColor }, { 7, 9, 4, 'x', 3 })
end)

H.test('looks: the admin command opens the creator once, for a real character only', function()
  local e, log, reg, cmd = server('esx', { db = { single = { skin = '{}' }, update = 1 } })
  cmd.charface(1, {})
  H.eq(#e.sent, 0)
  cmd.charface(9, { id = '4' })
  H.eq(e.sent[1].name, 'purefx_wardrobe:creatorOpen')
  H.eq(e.sent[1].src, 4)
  H.eq({ reg.lookSave[2](4, head(e)) }, { true })
  H.eq(log[#log][2], 'UPDATE `users` SET `skin` = ? WHERE `identifier` = ?')
  H.eq({ reg.lookSave[2](4, head(e)) }, { false, 'done' })
end)

H.test('looks: a wrong look, a non-freemode ped or a failed write is refused', function()
  local e, _, reg, cmd = server('qbox', { db = { single = nil, insert = function() return nil end } })
  H.eq({ reg.lookSave[2](5, 'x') }, { false, 'failed' })
  H.eq({ reg.lookSave[2](5, head(e)) }, { false, nil })
  cmd.charface(9, { id = '99' })
  H.eq(#e.sent, 0)
end)

H.test('looks: on WHIP the face goes through SetPlayerAppearance with the face tabs only', function()
  local got
  local saved = { model = 'mp_m_freemode_01', components = { ['11'] = { drawable = 4, texture = 0 } }, props = {}, hair = { style = 1 } }
  local core = {
    GetPlayer = function() return { metadata = { appearance = saved } } end,
    SetPlayerAppearance = function(src, look, o) got = { src, look, o } return true, look end,
  }
  local e, _, reg = server('whip', { core = core })
  H.eq({ reg.lookSave[2](5, head(e)) }, { true })
  H.eq({ got[1], got[3].only[1], got[2].components['11'].drawable, got[2].headBlend.mom, got[2].faceFeatures[14] }, { 5, 'heritage', 4, 25, 0.3 })
  local info = reg.lookGet[2](5)
  H.eq({ info.name, info.head.hair.style }, { 'Dee Novak', 1 })
end)

H.test('creator bridge: the whole contract; a saved face is put on at login, no face opens the creator', function()
  local opened, setHead = 0, nil
  local e = H.new({ side = 'client', globals = { PlayerPedId = function() return 1 end } })
  e.Config = { Locale = 'en' }
  e.load('shared/bridge.lua')
  e.load('shared/look.lua')
  e.load('bridge/framework/common.lua')
  local loaded
  e.Bridge.names = { framework = 'qbox' }
  e.Bridge.framework = { onLoaded = function(fn) loaded = fn end }
  e.Bridge.onReady = function(fn) fn() end
  local answer = { head = false, name = 'Dee' }
  e.Bridge.ui = { call = function(n) return n == 'lookGet' and answer or nil end }
  e.Creator = { open = false, edit = function(cancel, onClose) opened = opened + 1 e.closeIt = onClose return true end }
  e.Ped = { setHead = function(_, h) setHead = h end }
  e.load('bridge/creator/purefx.lua')
  local b = e.Bridge.build('creator', 'purefx', 'client')
  H.ok(e.Bridge.checkPart('creator', b, 'client'))
  local log = {}
  b.onDone(function() log[#log + 1] = 'done' end)
  b.onApplied(function() log[#log + 1] = 'applied' end)
  e.spawn(loaded)
  H.eq(opened, 1)
  e.closeIt(true)
  H.eq(log, { 'applied', 'done' })
  answer.head = head(e)
  e.spawn(loaded)
  H.eq(setHead.faceFeatures.jawBoneWidth, 0.3)
  H.eq(log, { 'applied', 'done', 'applied', 'done' })
end)

H.test('creator bridge: picked only by name, never by auto', function()
  local e = H.new({ side = 'server' })
  e.Config = {}
  e.load('shared/bridge.lua')
  local started = function(n) return n == 'qbx_core' end
  H.eq(e.Bridge.pick({ Framework = 'auto', Inventory = 'auto', Creator = 'auto' }, started).creator, 'none')
  H.eq(e.Bridge.pick({ Framework = 'auto', Inventory = 'auto', Creator = 'purefx' }, started).creator, 'purefx')
  H.eq(e.Bridge.pick({ Framework = 'whip', Inventory = 'auto', Creator = 'purefx' }, started).creator, 'purefx')
end)
