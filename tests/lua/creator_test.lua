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

local function saved(e) return { id = 1, skin = e.json.encode(head(e)) } end

local function server(framework, opts)
  opts = opts or {}
  local log, registered, commands, at = {}, {}, {}, {}
  local function q(kind)
    return { await = function(sql, v) log[#log + 1] = { kind, sql, v } local r = (opts.db or {})[kind] if type(r) == 'function' then return r(sql, v) end return r end }
  end
  local core = opts.core or {}
  local e = H.new({ globals = {
    MySQL = { single = q('single'), update = q('update'), insert = q('insert') },
    Whip = { core = setmetatable({}, { __index = function(_, n) return function(_, ...) return core[n](...) end end }) },
    GetPlayerPed = function(src) return src end,
    GetEntityModel = function(p) return p == 99 and 1 or MALE end,
    GetPlayerRoutingBucket = function(src) return at[src] or 3 end,
    SetPlayerRoutingBucket = function(src, b) at[src] = b log[#log + 1] = { 'bucket', src, b } end,
  } })
  e.Config = { Locale = 'en', CreatorOptions = opts.options or { bucket = true, bucketFrom = 50000 } }
  e.load('shared/locale.lua')
  e.load('shared/look.lua')
  e.Bridge = {
    names = { framework = framework, creator = opts.creator or 'purefx' },
    onReady = function(fn) fn() end,
    framework = { getCharId = function(src) return src and ('C' .. src) or nil end, isAdmin = function(src) return src == 9 end, getName = function() return 'Dee Novak' end,
      onUnloaded = function(fn) opts.unloaded = fn end },
    ui = { register = function(n, o, fn) registered[n] = { o, fn } end, command = function(n, o, fn) commands[n] = fn end, notify = function() end },
  }
  e.Starter = { needed = function(src) return src == 5 end }
  e.Shops = { fadeOk = function(_, fade) return not fade end }
  e.Audit = { add = function(...) log[#log + 1] = { 'audit', ... } end, admin = function() return 'admin' end, person = function() return 'p' end }
  e.load('server/looks.lua')
  return e, log, registered, commands
end

H.test('looks: nobody may save a free face unless the creator is due or an admin opened it', function()
  local db = {}
  local e, log, reg = server('qbox', { db = db })
  db.single = saved(e)
  local save = reg.lookSave[2]
  H.eq({ save(1, head(e)) }, { false, 'done' })
  H.eq(#log, 1)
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
  e, log, reg = server('qbox', { db = { single = function(sql) return sql:find('playerskins', 1, true) and row or nil end, update = function(sql, v) if sql:find('playerskins', 1, true) then put = v end return 1 end } })
  H.eq({ reg.lookSave[2](5, head(e)) }, { true })
  local skin = e.json.decode(put[1])
  H.eq({ put[2], skin.components[1].drawable, skin.hair.style, skin.hair.fade, skin.eyeColor }, { 7, 9, 4, 'x', 3 })
end)

H.test('looks: a look opened by staff saves once', function()
  local db = { update = 1 }
  local e, log, reg = server('esx', { db = db })
  db.single = saved(e)
  H.eq({ reg.lookSave[2](4, head(e)) }, { false, 'done' })
  e.Looks.allow(4, 30)
  H.eq({ reg.lookSave[2](4, head(e)) }, { true })
  H.eq(log[#log][2], 'UPDATE `users` SET `skin` = ? WHERE `identifier` = ?')
  H.eq({ reg.lookSave[2](4, head(e)) }, { false, 'done' })
end)

H.test('looks: what staff opened ends with its minutes and with the character', function()
  local opts = { db = { update = 1 } }
  local e, _, reg = server('esx', opts)
  opts.db.single = { skin = e.json.encode(head(e)) }
  e.Looks.allow(4, 30)
  e.advance(31 * 60000)
  H.eq({ reg.lookSave[2](4, head(e)) }, { false, 'done' })
  e.Looks.allow(4, 30)
  opts.unloaded(4)
  H.eq({ reg.lookSave[2](4, head(e)) }, { false, 'done' })
  e.Looks.allow(4, 30)
  e.advance(29 * 60000)
  H.eq({ reg.lookSave[2](4, head(e)) }, { true })
end)

H.test('looks: a wrong look, a non-freemode ped or a failed write is refused', function()
  local e, _, reg, cmd = server('qbox', { db = { single = nil, insert = function() return nil end } })
  H.eq({ reg.lookSave[2](5, 'x') }, { false, 'failed' })
  H.eq({ reg.lookSave[2](5, head(e)) }, { false, nil })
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
  e.Creator = { open = false, info = function() return answer end, edit = function(cancel, onClose) opened = opened + 1 e.closeIt = onClose return true end }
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

local function draftDb(rows)
  return {
    single = function(sql, v)
      if sql:find('purefx_drafts', 1, true) then return rows[v[1] .. '|' .. v[2]] end
      return rows.look
    end,
    update = function(sql, v)
      if sql:find('INSERT INTO `purefx_drafts`', 1, true) then rows[v[1] .. '|' .. v[2]] = { data = v[3] } return 1 end
      if sql:find('DELETE FROM `purefx_drafts`', 1, true) then rows[v[1] .. '|' .. v[2]] = nil return 1 end
      return 1
    end,
    insert = function() return 1 end,
  }
end

H.test('drafts: each change of a new character is kept, a drop mid-step resumes at that step', function()
  local rows = {}
  local e, _, reg = server('qbox', { db = draftDb(rows) })
  local h = head(e)
  h.faceFeatures.noseWidth = 0.7
  rows.look = saved(e)
  H.eq({ reg.lookDraft[2](1, h, 'hair') }, { false, 'done' })
  H.ok(reg.lookDraft[2](5, h, 'hair'))
  e.fire('playerDropped', 5)
  local info = reg.lookGet[2](5)
  H.eq({ info.draft.step, info.draft.head.faceFeatures.noseWidth, info.draft.head.faceFeatures.jawBoneWidth }, { 'hair', 0.7, 0.3 })
end)

H.test('drafts: a restart, a ban and an unban keep the draft; it goes only when the character is made', function()
  local rows = {}
  local e, _, reg = server('qbox', { db = draftDb(rows) })
  H.ok(reg.lookDraft[2](5, head(e), 'details'))
  e, _, reg = server('qbox', { db = draftDb(rows) })
  H.eq(reg.lookGet[2](5).draft.step, 'details')
  H.eq({ reg.lookSave[2](5, head(e)) }, { true })
  H.eq(rows['C5|creator'], nil)
  H.eq(reg.lookGet[2](5).draft, false)
end)

H.test('drafts: a bad look is refused, a bad step starts at Parents, a failed save keeps the draft', function()
  local rows = {}
  local db = draftDb(rows)
  local e, _, reg = server('qbox', { db = db })
  H.eq({ reg.lookDraft[2](5, 'x', 'face') }, { false, 'failed' })
  H.ok(reg.lookDraft[2](5, head(e), 'nowhere'))
  H.eq(reg.lookGet[2](5).draft.step, 'parents')
  db.insert = function() return nil end
  H.eq({ reg.lookSave[2](5, head(e)) }, { false, nil })
  H.ok(rows['C5|creator'])
end)

H.test('creator bridge: a draft reopens the creator at login, even over a saved face', function()
  local opened = 0
  local e = H.new({ side = 'client', globals = { PlayerPedId = function() return 1 end } })
  e.Config = { Locale = 'en' }
  e.load('shared/bridge.lua')
  e.load('shared/look.lua')
  e.load('bridge/framework/common.lua')
  local loaded
  e.Bridge.names = { framework = 'qbox' }
  e.Bridge.framework = { onLoaded = function(fn) loaded = fn end }
  e.Bridge.onReady = function(fn) fn() end
  e.Creator = { open = false, info = function() return { head = head(e), draft = { head = head(e), step = 'face' }, name = 'Dee' } end, edit = function() opened = opened + 1 e.Creator.open = true return true end }
  e.Ped = { setHead = function() end }
  e.load('bridge/creator/purefx.lua')
  local b = e.Bridge.build('creator', 'purefx', 'client')
  local log = {}
  b.onDone(function() log[#log + 1] = 'done' end)
  e.spawn(loaded)
  H.eq({ opened, log }, { 1, {} })
end)

H.test('whip hand-off: while creatorPending the face is a finished draft, WHIP gets nothing until the end', function()
  local rows, set = {}, 0
  local pending = true
  local core = {
    GetPlayer = function() return { metadata = { creatorPending = pending or nil } } end,
    SetPlayerAppearance = function() set = set + 1 return true end,
  }
  local e, _, reg = server('whip', { core = core, db = draftDb(rows) })
  H.ok(reg.lookDraft[2](7, head(e), 'hair'))
  H.eq({ reg.lookSave[2](7, head(e)) }, { true })
  H.eq({ set, reg.lookGet[2](7).draft.step }, { 0, 'done' })
  H.ok(reg.lookDraft[2](7, head(e), 'face'))
  H.eq(reg.lookGet[2](7).draft.step, 'face')
  pending = false
  H.eq(reg.lookGet[2](7).draft, false)
  H.eq({ reg.lookDraft[2](7, head(e), 'face') }, { false, 'done' })
  H.ok(reg.lookDone[2](7))
  H.eq(rows['C7|creator'], nil)
end)

local function handoff(info)
  local log, calls, whip = {}, {}, {}
  local e = H.new({ side = 'client', globals = { PlayerPedId = function() return 1 end, GetCurrentResourceName = function() return 'purefx_wardrobe' end } })
  e.Config = { Locale = 'en' }
  e.load('shared/bridge.lua')
  e.load('shared/look.lua')
  e.load('bridge/framework/common.lua')
  local loaded
  e.Bridge.names = { framework = 'whip' }
  e.Bridge.framework = { onLoaded = function(fn) loaded = fn end }
  e.Bridge.onReady = function(fn) fn() end
  e.Bridge.ui = { call = function(n, ...) calls[#calls + 1] = { n, ... } return n == 'lookGet' and info or true end }
  e.Whip = { core = setmetatable({}, { __index = function(_, n) return function(_, ...) whip[#whip + 1] = { n, ... } if n == 'FinishNewCharacter' then return true end end end }) }
  e.Creator = { open = false, info = function() return info end, edit = function(cancel, onClose) log[#log + 1] = 'creator' e.closeIt = onClose return true end }
  e.Ped = { setHead = function() end }
  e.load('bridge/creator/purefx.lua')
  local b = e.Bridge.build('creator', 'purefx', 'client')
  b.onDone(function() log[#log + 1] = 'done' end)
  return e, b, log, calls, whip, loaded
end

H.test('whip hand-off: our creator opens behind the black screen of WHIP, then the first outfit, then WHIP finishes', function()
  local info = { head = false, draft = false, name = 'Dee' }
  local e, b, log, calls, whip, loaded = handoff(info)
  local appearance = { model = 'mp_f_freemode_01', components = { ['11'] = { drawable = 2 } }, headBlend = { mom = 21 } }
  e.fire('whip_core:appearance:creatorHandoff', '', { resource = 'other_res', appearance = appearance, gender = 'female' })
  H.eq({ log, #whip }, { {}, 0 })
  b.settled()
  H.eq(#whip, 0)
  e.fire('whip_core:appearance:creatorHandoff', '', { resource = 'purefx_wardrobe', appearance = appearance, gender = 'female' })
  H.eq({ log, whip[1] }, { { 'creator' }, { 'SetScreenOpen', true, 'purefx_creator' } })
  e.spawn(loaded)
  H.eq(log, { 'creator' })
  e.closeIt(true)
  H.eq(log, { 'creator', 'done' })
  info.draft = { head = head(e), step = 'done' }
  info.draft.head.faceFeatures.noseWidth = 0.4
  b.settled()
  H.eq(whip[2], { 'SetScreenOpen', false, 'purefx_creator' })
  H.eq({ whip[3][1], whip[3][2].model, whip[3][2].components['11'].drawable, whip[3][2].headBlend.mom, whip[3][2].faceFeatures[1] }, { 'FinishNewCharacter', 'mp_f_freemode_01', 2, 25, 0.4 })
  H.eq(calls[#calls][1], 'lookDone')
  b.settled()
  H.eq(#whip, 3)
end)

H.test('whip hand-off: a drop after the face goes straight to the first outfit; one mid-face opens the creator again', function()
  local info = { head = false, draft = { head = false, step = 'done' }, name = 'Dee' }
  local e, b, log = handoff(info)
  info.draft.head = head(e)
  e.fire('whip_core:appearance:creatorHandoff', '', { resource = 'purefx_wardrobe', appearance = { model = 'mp_m_freemode_01' } })
  H.eq(log, { 'done' })
  info.draft.step = 'hair'
  e.fire('whip_core:appearance:creatorHandoff', '', { resource = 'purefx_wardrobe', appearance = { model = 'mp_m_freemode_01' } })
  H.eq(log, { 'done', 'creator' })
end)

local function buckets(log)
  local out = {}
  for _, l in ipairs(log) do if l[1] == 'bucket' then out[#out + 1] = l[2] .. '>' .. l[3] end end
  return out
end

H.test('looks: a new character is made in a bucket of its own and goes back when the look is saved', function()
  local db = { insert = function() return 1 end, update = 1 }
  local e, log, reg = server('qbox', { db = db })
  db.single = saved(e)
  local bucket = reg.lookBucket[2]
  H.eq({ bucket(1, true) }, { false, 'done' })
  H.ok(bucket(5, true))
  H.ok(bucket(5, true))
  H.ok(bucket(5, false))
  H.ok(bucket(5, false))
  H.ok(bucket(5, true))
  H.eq({ reg.lookSave[2](5, head(e)) }, { true })
  H.eq(buckets(log), { '5>50005', '5>3', '5>50005', '5>3' })
end)

H.test('looks: no private bucket when it is turned off, on WHIP, or for a player who left', function()
  local _, log, reg = server('qbox', { options = { bucket = false, bucketFrom = 50000 } })
  H.eq({ reg.lookBucket[2](5, true) }, { false, 'done' })
  local _, log2, reg2 = server('whip')
  H.eq({ reg2.lookBucket[2](5, true) }, { false, 'done' })
  local e3, log3, reg3 = server('qbox')
  H.ok(reg3.lookBucket[2](5, true))
  e3.fire('playerDropped', 5)
  H.ok(reg3.lookBucket[2](5, false))
  H.eq({ buckets(log), buckets(log2), buckets(log3) }, { {}, {}, { '5>50005' } })
  local e4, log4, reg4 = server('qbox')
  H.ok(reg4.lookBucket[2](5, true))
  e4.fire('onResourceStop', '', 'other')
  e4.fire('onResourceStop', '', 'purefx_wardrobe')
  H.eq(buckets(log4), { '5>50005', '5>3' })
end)

H.test('looks: a logout in the creator puts the player back, unless the framework already moved them', function()
  local opts = {}
  local _, log, reg = server('qbox', opts)
  H.ok(reg.lookBucket[2](5, true))
  opts.unloaded(5)
  H.eq(buckets(log), { '5>50005', '5>3' })
  local e
  e, log, reg = server('qbox', opts)
  H.ok(reg.lookBucket[2](5, true))
  e.SetPlayerRoutingBucket(5, 77)
  opts.unloaded(5)
  H.ok(reg.lookBucket[2](5, false))
  H.eq(buckets(log), { '5>50005', '5>77' })
end)

local function creatorClient(options, radarHidden, wasSafe)
  local log = {}
  local e = H.new({ side = 'client', globals = { PlayerPedId = function() return 1 end, PlayerId = function() return 0 end, FreezeEntityPosition = function() end, ClearPedTasks = function() end,
    RequestStreamedTextureDict = function() end, HasStreamedTextureDictLoaded = function() return true end, SetStreamedTextureDictAsNoLongerNeeded = function() end,
    IsRadarHidden = function() return radarHidden end, DisplayRadar = function(on) log[#log + 1] = 'radar ' .. tostring(on) end,
    GetPlayerInvincible = function() return wasSafe end, SetPlayerInvincible = function(_, on) log[#log + 1] = 'safe ' .. tostring(on) end } })
  e.Config, e.Texts = { Locale = 'en', CreatorOptions = options }, {}
  e.load('shared/look.lua')
  local h = head(e)
  e.Ped = { gender = function() return 'm' end, getHead = function() return e.Look.clean(h) end, headChoices = function() return {} end, setHead = function() end }
  e.Menu = { isOpen = function() return false end }
  e.Bridge = { onReady = function(fn) fn() end, framework = { onUnloaded = function(fn) e.unload = fn end }, ui = { clearPrompt = function() end, screen = function() end, call = function(n, on) log[#log + 1] = n .. ' ' .. tostring(on) return true end } }
  e.Camera = { on = function() end, off = function() end, preset = function() end }
  e.Hair = { pause = function() end }
  e.load('client/creator.lua')
  return e, log
end

H.test('creator client: a new character gets its bucket and only the steps turned on; radar and damage come back as they were', function()
  local e, log = creatorClient({ steps = { parents = true, face = false, hair = true }, bucket = true, invincible = true, hideRadar = true }, false, false)
  H.ok(e.Creator.start({ exit = false, onSave = function() return true end }))
  local sent = e.nuiMessages[#e.nuiMessages]
  H.eq(sent.steps, { 'parents', 'hair', 'details' })
  e.callNui('creatorSave', { head = head(e) })
  H.eq(log, { 'radar false', 'safe true', 'lookBucket true', 'radar true', 'safe false' })
end)

H.test('creator client: a shop gets no bucket and no step list; a hidden radar or a god-mode player is left alone', function()
  local e, log = creatorClient({ steps = {}, bucket = true, invincible = true, hideRadar = true }, true, true)
  H.ok(e.Creator.start({ exit = true, shop = { kind = 'barber' }, onSave = function() return true end }))
  H.eq(e.nuiMessages[#e.nuiMessages].steps, nil)
  e.callNui('creatorExit')
  H.eq(log, {})
end)

H.test('looks: a character without a saved look may save one, once, with the first outfit off or already taken', function()
  local db = { single = nil, update = 1 }
  local e, _, reg = server('qbox', { db = db })
  db.insert = function(_, v) db.single = { id = 1, skin = v[3] } return 1 end
  H.eq(reg.lookGet[2](1).create, true)
  H.eq({ reg.lookBucket[2](1, true) }, { true })
  H.eq({ reg.lookSave[2](1, head(e)) }, { true })
  H.eq({ reg.lookGet[2](1).create, reg.lookGet[2](1).draft }, { false, false })
  H.eq({ reg.lookSave[2](1, head(e)) }, { false, 'done' })
  H.eq({ reg.lookDraft[2](1, head(e), 'hair') }, { false, 'done' })
  e.Bridge.framework.getCharId = function() return nil end
  db.single = nil
  H.eq({ reg.lookSave[2](1, head(e)) }, { false, 'done' })
  local w, _, whip = server('whip', { core = { GetPlayer = function() return { metadata = {} } end } })
  H.eq({ whip.lookSave[2](1, head(w)) }, { false, 'done' })
end)

local function login(db, needed)
  local s, _, reg = server('qbox', { db = db })
  s.Starter.needed = function() return needed == true end
  s.load('server/guard.lua')
  local t = { closed = 0, applied = 0, busy = 0 }
  local e = H.new({ side = 'client', globals = { PlayerPedId = function() return 1 end, PlayerId = function() return 0 end, FreezeEntityPosition = function(_, on) t.frozen = on end, ClearPedTasks = function() end,
    RequestStreamedTextureDict = function() end, HasStreamedTextureDictLoaded = function() return true end, SetStreamedTextureDictAsNoLongerNeeded = function() end } })
  e.Config, e.Texts = { Locale = 'en', CreatorOptions = { steps = {}, bucket = true } }, {}
  e.load('shared/bridge.lua')
  e.load('shared/look.lua')
  e.load('bridge/framework/common.lua')
  e.Ped = { gender = function() return 'm' end, getHead = function() return e.Look.clean(head(e)) end, headChoices = function() return {} end, setHead = function() end }
  e.Menu = { isOpen = function() return false end }
  e.Camera = { on = function() end, off = function() end, preset = function() end }
  e.Hair = { pause = function() end }
  local loaded
  e.Bridge.names = { framework = 'qbox', creator = 'purefx' }
  e.Bridge.onReady = function(fn) fn() end
  e.Bridge.framework = { onLoaded = function(fn) loaded = fn end, onUnloaded = function() end }
  e.Bridge.ui = { clearPrompt = function() end, screen = function() end, call = function(n, ...)
    s.now = e.now
    if not s.Guard.rate(1, n, reg[n][1].rate) then
      t.busy = t.busy + 1
      return false, 'busy'
    end
    return reg[n][2](1, ...)
  end }
  e.load('client/creator.lua')
  e.load('bridge/creator/purefx.lua')
  e.Bridge.build('creator', 'purefx', 'client').onDone(function() t.closed = t.closed + 1 end)
  t.login = function()
    e.spawn(loaded)
    return e.nuiMessages[#e.nuiMessages]
  end
  return e, t
end

H.test('creator at login: with the first outfit turned off a new character can still save and get out', function()
  local db = { update = 1 }
  db.insert = function(_, v) db.single = { id = 1, skin = v[3] } return 1 end
  local e, t = login(db)
  H.eq({ t.login().exit, t.frozen, e.nuiFocus }, { false, true, true })
  H.eq(e.callNui('creatorSave', { head = head(e) }).ok, true)
  H.eq({ e.Creator.open, t.frozen, e.nuiFocus, t.closed }, { false, false, false, 1 })
end)

H.test('creator at login: the name and the draft of last time are there, asked for once', function()
  local rows = {}
  local db = draftDb(rows)
  local e, t = login(db, true)
  local h = head(e)
  h.faceFeatures.noseWidth = 0.7
  rows['C1|creator'] = { data = e.json.encode({ head = h, step = 'hair' }) }
  local m = t.login()
  H.eq({ m.name, m.step, m.head.faceFeatures.noseWidth, t.busy }, { 'Dee Novak', 'hair', 0.7, 0 })
end)

H.test('creator: opened by a script for someone who has a look, it can be left', function()
  local db = { update = 1 }
  local e, t = login(db)
  db.single = saved(e)
  e.spawn(e.Creator.edit, false, function(done) t.saved = done end)
  H.eq(e.nuiMessages[#e.nuiMessages].exit, true)
  H.eq(e.callNui('creatorSave', { head = head(e) }).why, 'done')
  e.callNui('creatorExit')
  H.eq({ e.Creator.open, t.frozen, e.nuiFocus, t.saved }, { false, false, false, false })
end)

H.test('creator: a refused first question is asked again, so nobody is locked in or loses the draft', function()
  local db = { update = 1 }
  local e, t = login(db)
  db.single = saved(e)
  e.Bridge.ui.call('lookGet')
  e.spawn(e.Creator.edit, false)
  e.advance(1500)
  H.eq({ t.busy, e.nuiMessages[#e.nuiMessages].exit, e.nuiMessages[#e.nuiMessages].name }, { 1, true, 'Dee Novak' })
end)

H.test('creator client: a stop of the resource gives everything back at once, a logout too', function()
  local options = { steps = {}, bucket = false, invincible = true, hideRadar = true }
  local e, log = creatorClient(options, false, false)
  e.Ped.setHead = function(_, _, _, now) log[#log + 1] = 'head' if not now then e.Wait(0) end log[#log + 1] = 'head done' end
  H.ok(e.Creator.start({ exit = true, onSave = function() return true end }))
  local wait = e.Wait
  e.Wait = function() error('no wait on a stop') end
  e.fire('onResourceStop', '', 'purefx_wardrobe')
  e.Wait = wait
  H.eq(log, { 'radar false', 'safe true', 'radar true', 'safe false', 'head', 'head done' })
  H.eq({ e.Creator.open, e.nuiFocus }, { false, false })
  e, log = creatorClient(options, false, false)
  H.ok(e.Creator.start({ exit = false, onSave = function() return true end, onClose = function() log[#log + 1] = 'closed' end }))
  e.unload()
  H.eq(log, { 'radar false', 'safe true', 'radar true', 'safe false' })
  H.eq({ e.Creator.open, e.nuiFocus }, { false, false })
  H.ok(e.Creator.start({ exit = false, onSave = function() return true end }))
end)

H.test('creator client: a logout while the creator still loads its pictures keeps the mouse free', function()
  local e = creatorClient({ steps = {} }, true, true)
  local loaded = false
  e.HasStreamedTextureDictLoaded = function() return loaded end
  e.spawn(e.Creator.start, { exit = false, onSave = function() return true end })
  H.ok(e.Creator.open)
  e.unload()
  loaded = true
  e.advance(1000)
  H.eq({ e.Creator.open, e.nuiFocus }, { false, false })
end)
