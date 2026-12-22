local H = require('harness')

local function server(opts)
  opts = opts or {}
  local saved, notes, sent, unloaded = {}, {}, {}, nil
  local e = H.new({ files = { ['lists/peds.json'] = '["a_c_boar","s_m_y_cop_01"]' }, globals = {
    IsPlayerAceAllowed = function(src, ace) return src == 4 and ace == 'peds.vip' end,
  } })
  e.Config = { PedMenu = { command = 'pedmenu', aliases = { 'charface' }, minutes = 30, allow = opts.allow or { jobs = { 'actor' }, aces = { 'peds.vip' }, citizens = { 'C5' } } } }
  e.DB = {
    ped = function(cid) return saved[cid] end,
    pedPut = function(cid, m) saved[cid] = m return true end,
    pedDrop = function(cid) saved[cid] = nil return true end,
  }
  local calls, commands, allowed = {}, {}, {}
  e.Bridge = {
    onReady = function(fn) fn() end,
    framework = {
      onUnloaded = function(fn) unloaded = fn end,
      getCharId = function(src) return (src > 0 and src < 8 or src == 9) and ('C' .. src) or nil end,
      isAdmin = function(src) return src == 9 end,
      hasJob = function(src, job) return src == 3 and job == 'actor' end,
    },
    ui = { register = function(n, _, fn) calls[n] = fn end, command = function(n, _, fn) commands[n] = fn end,
      notify = function(src, kind, key) notes[#notes + 1] = { src, key } end },
  }
  e.Looks = { allow = function(src, minutes) H.eq(minutes, 30) allowed[#allowed + 1] = src end }
  e.Audit = { add = function() end, admin = function() return 'x' end, person = function() return 'p' end }
  e.TriggerClientEvent = function(n, src) sent[#sent + 1] = n .. '>' .. src end
  e.L = function(k) return k end
  e.load('server/peds.lua')
  return e, { calls = calls, commands = commands, allowed = allowed, sent = sent, saved = saved, notes = notes, unload = function(src) unloaded(src) end }
end

H.test('pedmenu: staff open it for anyone, others only for themselves when the config lets them, the console needs an id', function()
  local _, t = server()
  local open = t.commands.pedmenu
  open(9, { id = 2 })
  open(9, {})
  open(1, {})
  open(1, { id = 2 })
  open(3, {})
  open(3, { id = 2 })
  open(4, {})
  open(5, {})
  open(0, {})
  open(0, { id = 6 })
  open(9, { id = 50 })
  H.eq(t.sent, { 'purefx_wardrobe:pedMenu>2', 'purefx_wardrobe:pedMenu>9', 'purefx_wardrobe:pedMenu>3', 'purefx_wardrobe:pedMenu>4', 'purefx_wardrobe:pedMenu>5', 'purefx_wardrobe:pedMenu>6' })
  H.eq(t.allowed, { 2, 9, 3, 4, 5, 6 })
  H.eq(t.notes, { { 9, 'player_not_found' } })
  H.ok(t.commands.charface)
end)

H.test('pedmenu: a ped is saved only from an opened menu, only from the list, and false goes back to the character', function()
  local e, t = server()
  local set, get = t.calls.pedSet, t.calls.pedGet
  H.eq({ set(2, 'a_c_boar') }, { false, 'done' })
  t.commands.pedmenu(9, { id = 2 })
  H.eq({ set(2, 'not_a_ped') }, { false, 'failed' })
  H.eq({ set(2, 'mp_m_freemode_01') }, { false, 'failed' })
  H.ok(set(2, 'S_M_Y_COP_01'))
  H.eq({ get(2), get(3) }, { 's_m_y_cop_01', false })
  e.advance(31 * 60000)
  H.eq({ set(2, 'a_c_boar') }, { false, 'done' })
  t.commands.pedmenu(9, { id = 2 })
  H.ok(set(2, false))
  H.eq(get(2), false)
  t.commands.pedmenu(9, { id = 2 })
  t.unload(2)
  H.eq({ set(2, 'a_c_boar') }, { false, 'done' })
end)

local function client(start)
  local log, model = {}, start or 'mp_m_freemode_01'
  local e = H.new({ side = 'client', files = { ['lists/peds.json'] = '["a_c_boar","s_m_y_cop_01"]' }, globals = {
    PlayerPedId = function() return 1 end, PlayerId = function() return 0 end, FreezeEntityPosition = function() end, ClearPedTasks = function() end,
    RequestStreamedTextureDict = function() end, HasStreamedTextureDictLoaded = function() return true end, SetStreamedTextureDictAsNoLongerNeeded = function() end,
    GetEntityModel = function() return H.joaat(model) end } })
  e.LocalPlayer = { state = setmetatable({}, { __index = { set = function(self, k, v) rawset(self, k, v) end } }) }
  e.Config, e.Texts = { Locale = 'en', CreatorOptions = { steps = {} } }, {}
  e.load('shared/look.lua')
  local h = { headBlend = { shapeFirst = 1 }, faceFeatures = {}, headOverlays = {}, hair = { style = 4 }, eyeColor = 0 }
  e.Ped = { gender = function() return model:find('freemode') and 'm' or nil end, getHead = function() return e.Look.clean(h) end, headChoices = function() return {} end,
    setHead = function() log[#log + 1] = 'head' end, setModel = function(m) model = type(m) == 'number' and 'mp_m_freemode_01' or m log[#log + 1] = 'model ' .. model return 1 end }
  e.Dress = { again = function() log[#log + 1] = 'clothes' end }
  e.Menu = { isOpen = function() return false end }
  e.Bridge = { names = { framework = 'qbox' }, onReady = function(fn) fn() end, framework = { onLoaded = function() end, onUnloaded = function() end, isLoaded = function() return false end },
    ui = { clearPrompt = function() end, screen = function() end, notify = function(_, k) log[#log + 1] = 'note ' .. k end,
      call = function(n, a) log[#log + 1] = n .. ' ' .. tostring(a) if n == 'pedGet' then return e.savedPed or false end if n == 'lookGet' then return { head = h } end return true end } }
  e.Camera = { on = function() end, off = function() end, preset = function() end }
  e.Hair = { pause = function() end }
  e.load('client/creator.lua')
  e.load('client/peds.lua')
  return e, log
end

H.test('pedmenu client: pick a ped and save it; cancel puts the character back; an unknown ped is ignored', function()
  local e, log = client()
  e.fire('purefx_wardrobe:pedMenu', 65535)
  H.eq(e.nuiMessages[#e.nuiMessages].peds, { 'a_c_boar', 's_m_y_cop_01' })
  e.callNui('creatorPed', { model = 'not_a_ped' })
  e.callNui('creatorPed', { model = 'a_c_boar' })
  e.callNui('creatorSave', { head = {} })
  H.eq(log, { 'pedGet nil', 'lookGet nil', 'model a_c_boar', 'pedSet a_c_boar' })
  e.savedPed = 'a_c_boar'
  log = {}
  local e2, log2 = client('a_c_boar')
  e2.savedPed = 'a_c_boar'
  e2.fire('purefx_wardrobe:pedMenu', 65535)
  H.eq(log2[#log2], 'note only_freemode')
end)

H.test('pedmenu client: from a ped, back to the character saves the look and drops the ped', function()
  local e, log = client()
  e.savedPed = 'a_c_boar'
  e.fire('purefx_wardrobe:pedMenu', 65535)
  H.eq(e.nuiMessages[#e.nuiMessages].ped, 'a_c_boar')
  e.callNui('creatorPed', { model = '', head = {} })
  e.callNui('creatorExit')
  H.eq(log[#log], 'model a_c_boar')
  e.fire('purefx_wardrobe:pedMenu', 65535)
  e.callNui('creatorPed', { model = '' })
  local n = #log
  e.callNui('creatorSave', { head = { headBlend = {}, faceFeatures = {}, headOverlays = {}, hair = { style = 4 }, eyeColor = 0 } })
  H.eq({ log[n + 1], log[n + 2] }, { 'pedSet false', 'head' })
end)

local function slow()
  local st, model, ready = { mother = 0, nose = 0, blend = 0 }, 'mp_m_freemode_01', {}
  local names = { 'slow_ped', 'fast_ped', 'mp_m_freemode_01' }
  local e
  e = H.new({ side = 'client', files = { ['lists/peds.json'] = '["slow_ped","fast_ped"]', ['data/tattoos.json'] = '{}' }, globals = {
    PlayerPedId = function() return 1 end, PlayerId = function() return 0 end, FreezeEntityPosition = function(_, on) st.frozen = on end, ClearPedTasks = function() end,
    RequestStreamedTextureDict = function() end, HasStreamedTextureDictLoaded = function() return true end, SetStreamedTextureDictAsNoLongerNeeded = function() end,
    GetEntityModel = function() return H.joaat(model) end, IsModelInCdimage = function() return true end, SetModelAsNoLongerNeeded = function() end, SetPedDefaultComponentVariation = function() end,
    RequestModel = function(h) ready[h] = ready[h] or e.now + (h == H.joaat('slow_ped') and 2000 or 20) end, HasModelLoaded = function(h) return e.now >= (ready[h] or math.huge) end,
    SetPlayerModel = function(_, h) for _, n in ipairs(names) do if H.joaat(n) == h then model = n end end end,
    SetPedHeadBlendData = function(_, mother) st.mother, st.blend = mother, e.now end, HasPedHeadBlendFinished = function() return e.now - st.blend >= 40 end,
    SetPedFaceFeature = function(_, i, v) if i == 0 then st.nose = v end end, SetPedHeadOverlay = function() end, SetPedComponentVariation = function() end, SetPedHairColor = function() end, SetPedEyeColor = function() end,
    GetPedDecorations = function() return {} end } })
  e.LocalPlayer = { state = setmetatable({}, { __index = { set = function(self, k, v) rawset(self, k, v) end } }) }
  e.Config, e.Texts = { Locale = 'en', CreatorOptions = { steps = {} } }, {}
  e.load('shared/look.lua')
  e.load('client/ped.lua')
  function st.head(mother, nose)
    return e.Look.clean({ headBlend = { shapeFirst = mother }, faceFeatures = { noseWidth = nose or 0 }, headOverlays = {}, hair = { style = 4 }, eyeColor = 0 })
  end
  e.Ped.getHead = function() return st.head(st.mother, st.nose) end
  e.Ped.headChoices = function() return {} end
  e.Dress = { again = function() end }
  e.Menu = { isOpen = function() return false end }
  e.Bridge = { names = { framework = 'qbox' }, onReady = function(fn) fn() end, framework = { onLoaded = function() end, onUnloaded = function() end, isLoaded = function() return false end },
    ui = { clearPrompt = function() end, screen = function() end, notify = function() end, call = function(n, a)
      if n == 'pedSet' then st.saved = a end
      if n == 'lookGet' then return { head = st.head(0) } end
      return n ~= 'pedGet'
    end } }
  e.Camera = { on = function() end, off = function() end, preset = function() end }
  e.Hair = { pause = function() end }
  e.load('client/creator.lua')
  e.load('client/peds.lua')
  e.fire('purefx_wardrobe:pedMenu', 65535)
  e.advance(100)
  function st.click(name, d)
    e.callNui(name, d)
    e.advance(100)
  end
  return e, st, function() return model end
end

H.test('pedmenu client: a ped that loads slowly never lands after a cancel or a later pick', function()
  local e, st, model = slow()
  st.click('creatorPed', { model = 'slow_ped' })
  st.click('creatorExit')
  e.advance(5000)
  H.eq({ model(), st.frozen, e.Creator.open }, { 'mp_m_freemode_01', false, false })
  e, st, model = slow()
  st.click('creatorPed', { model = 'slow_ped' })
  st.click('creatorPed', { model = 'fast_ped' })
  st.click('creatorSave', {})
  e.advance(5000)
  H.eq({ st.saved, model(), st.frozen }, { 'fast_ped', 'fast_ped', false })
end)

H.test('pedmenu client: a ped saved while it still loads comes on and can walk', function()
  local e, st, model = slow()
  st.click('creatorPed', { model = 'slow_ped' })
  st.click('creatorSave', {})
  e.advance(5000)
  H.eq({ st.saved, model(), st.frozen }, { 'slow_ped', 'slow_ped', false })
end)

H.test('pedmenu client: cancel right after two changes puts the parents of before back, and a second click does nothing', function()
  local e, st = slow()
  e.callNui('creatorLook', { head = st.head(30, 0.5) })
  e.advance(5)
  e.callNui('creatorLook', { head = st.head(40, 0.9) })
  e.advance(5)
  e.callNui('creatorExit')
  e.callNui('creatorExit')
  e.callNui('creatorLook', { head = st.head(41, 0.8) })
  e.advance(3000)
  H.eq({ st.mother, st.nose, e.Creator.open, st.frozen }, { 0, 0.0, false, false })
end)
