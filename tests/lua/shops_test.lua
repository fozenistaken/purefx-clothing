local H = require('harness')

local function head(e)
  local h = { headBlend = { shapeFirst = 25, shapeSecond = 13, shapeThird = 0, skinFirst = 25, skinSecond = 13, skinThird = 0, shapeMix = 0.5, skinMix = 0.5, thirdMix = 0 },
    faceFeatures = {}, headOverlays = {}, hair = { style = 4, texture = 0, color = 1, highlight = 2 }, eyeColor = 3 }
  for _, k in ipairs(e.Look.FEATURES) do h.faceFeatures[k] = 0 end
  for _, k in ipairs(e.Look.OVERLAYS) do h.headOverlays[k] = { style = 0, opacity = 0, color = 0, secondColor = 0 } end
  return h
end

local function server(opts)
  opts = opts or {}
  local w = { rows = {}, skin = nil, charged = {}, refunded = {}, current = true, money = opts.money or 1000, pos = opts.pos or H.vec(0, 0, 0) }
  local function q(kind)
    return { await = function(sql, v)
      if sql:find('purefx_drafts', 1, true) then
        local key = v[1] .. '|' .. v[2]
        if kind == 'single' then return w.rows[key] end
        if sql:find('DELETE', 1, true) then w.rows[key] = nil else w.rows[key] = { data = v[3] } end
        return 1
      end
      if kind == 'single' then return w.skin and { id = 1, skin = w.skin } or nil end
      if kind == 'update' then
        if opts.saveFails then return 0 end
        w.skin = v[1]
        return 1
      end
    end }
  end
  local e = H.new({ files = { ['data/tattoos.json'] = opts.catalog or '{"version":1,"tattoos":[{"collection":"ink_overlays","name":"Ink_M_Arm","zone":"ZONE_LEFT_ARM","type":"tattoo","gender":"m","label":"INK_1","cost":5000},{"collection":"ink_overlays","name":"Ink_F_Back","zone":"ZONE_TORSO","type":"tattoo","gender":"f","label":"INK_2","cost":3000},{"collection":"ink_overlays","name":"Ink_Any","zone":"ZONE_HEAD","type":"tattoo","gender":"","label":"INK_3","cost":1000},{"collection":"ink_overlays","name":"Ink_Award","zone":"ZONE_HEAD","type":"tattoo","gender":"","cost":0},{"collection":"ink_overlays","name":"Ink_Badge","zone":"ZONE_TORSO","type":"badge","gender":"","cost":0},{"collection":"mp_overlays","name":"FM_M_Hair_001_a","zone":"ZONE_HEAD","type":"tattoo","gender":"m","cost":0},{"collection":"mp_overlays","name":"FM_F_Hair_001_a","zone":"ZONE_HEAD","type":"tattoo","gender":"f","cost":0}]}' }, globals = {
    MySQL = { single = q('single'), update = q('update'), insert = q('insert') },
    GetPlayerPed = function(src) return src end,
    GetEntityModel = function() return H.joaat('mp_m_freemode_01') end,
    GetEntityCoords = function() return w.pos end,
  } })
  e.Config = { Locale = 'en', PayWith = { 'cash', 'bank' }, Shops = {
    barber = { prices = { hair = 40, hairColour = 30, fade = 20, eyebrows = 15, beard = 20, chestHair = 15, makeup = 25 }, places = {} },
    surgeon = { prices = { nose = 500, eyebrows = 300, cheeks = 400, eyes_mouth = 400, jaw = 500, chin = 400, neck = 300 }, places = {} },
    tattoo = { prices = { percent = 10, remove = 250 }, max = 3, places = {} },
  } }
  e.load('shared/locale.lua')
  e.load('shared/look.lua')
  local registered = {}
  e.Bridge = {
    names = { framework = 'qbox', creator = 'purefx' },
    onReady = function(fn) fn() end,
    framework = {
      onUnloaded = function() end,
      getCharId = function(src) return 'C' .. src end,
      isCurrent = function() return w.current end,
      charge = function(src, account, amount)
        if amount > w.money then return nil end
        w.money = w.money - amount
        w.charged[#w.charged + 1] = { src, account, amount }
        return { amount = amount }
      end,
      refund = function(receipt, amount) w.money = w.money + amount w.refunded[#w.refunded + 1] = amount end,
      getName = function() return 'Dee' end,
    },
    ui = { register = function(n, o, fn) registered[n] = fn end, command = function() end, notify = function() end },
  }
  e.Starter = { needed = function() return false end }
  e.Audit = { add = function() end }
  e.Live = { shops = function(kind)
    if kind == 'barber' then return { { id = 'b1', coords = H.vec(0, 0, 0), radius = 3.0, prices = { hair = 60 } } } end
    if kind == 'surgeon' then return { { id = 's1', coords = H.vec(100, 0, 0), radius = 3.0 } } end
    if kind == 'tattoo' then return { { id = 't1', coords = H.vec(200, 0, 0), radius = 3.0, prices = { remove = 100 } } } end
    return {}
  end }
  e.load('server/guard.lua')
  e.load('server/looks.lua')
  e.load('server/shops.lua')
  w.skin = e.json.encode(head(e))
  local function call(name, ...)
    local r = e.spawn(registered[name], ...)
    return table.unpack(r.values, 1, r.values.n)
  end
  return e, w, call
end

H.test('shops: open only near a place of that kind, with that place\'s own prices', function()
  local e, w, call = server()
  local info = call('shopOpen', 5, 'barber')
  H.eq({ info.prices.hair, info.prices.beard, info.pay[2], info.draft }, { 60, 20, 'bank', false })
  H.eq({ call('shopOpen', 5, 'surgeon') }, { false, 'far' })
  H.eq({ call('shopOpen', 5, 'tailor') }, { false, 'far' })
  w.pos = H.vec(50, 0, 0)
  H.eq({ call('shopOpen', 5, 'barber') }, { false, 'far' })
end)

H.test('shops: paying charges the changed services once, saves only the shop\'s parts and ends the basket', function()
  local e, w, call = server()
  local to = head(e)
  to.hair.style, to.headOverlays.beard = 9, { style = 3, opacity = 0.9, color = 2, secondColor = 0 }
  to.headBlend.shapeFirst, to.faceFeatures.noseWidth = 7, 0.6
  H.ok(call('shopDraft', 5, 'barber', to, 'details'))
  H.eq({ call('shopPay', 5, 'barber', to, 'cash') }, { true, 80 })
  H.eq(w.charged, { { 5, 'cash', 80 } })
  local saved = e.json.decode(w.skin)
  H.eq({ saved.hair.style, saved.headOverlays.beard.style, saved.headBlend.shapeFirst, saved.faceFeatures.noseWidth }, { 9, 3, 25, 0 })
  H.eq(w.rows['C5|barber'], nil)
  H.eq({ call('shopPay', 5, 'barber', to, 'cash') }, { true, 0 })
  H.eq(#w.charged, 1)
end)

H.test('shops: no money, a wrong account or another character charges and saves nothing', function()
  local e, w, call = server({ money = 10 })
  local to = head(e)
  to.hair.color = 9
  local before = w.skin
  H.eq({ call('shopPay', 5, 'barber', to, 'cash') }, { false, 'money' })
  H.eq({ call('shopPay', 5, 'barber', to, 'crypto') }, { false, 'money' })
  H.eq(w.skin, before)
  w.money, w.current = 1000, false
  H.eq({ call('shopPay', 5, 'barber', to, 'bank') }, { false, 'failed' })
  H.eq({ w.money, w.refunded, w.skin }, { 1000, { 30 }, before })
end)

H.test('shops: a failed save gives the money back and keeps the basket', function()
  local e, w, call = server({ saveFails = true })
  local to = head(e)
  to.faceFeatures.jawBoneWidth = 0.5
  w.pos = H.vec(100, 0, 0)
  H.ok(call('shopDraft', 5, 'surgeon', to, 'face'))
  H.eq({ call('shopPay', 5, 'surgeon', to, 'bank') }, { false, 'failed' })
  H.eq({ w.money, w.refunded }, { 1000, { 500 } })
  H.ok(w.rows['C5|surgeon'])
end)

H.test('shops: an unpaid basket survives a drop and a restart, and reopens at its step; cancel ends it', function()
  local e, w, call = server()
  local to = head(e)
  to.hair.color = 12
  H.ok(call('shopDraft', 5, 'barber', to, 'details'))
  e.fire('playerDropped', 5)
  local rows = w.rows
  e, w, call = server()
  w.rows = rows
  local info = call('shopOpen', 5, 'barber')
  H.eq({ info.draft.step, info.draft.head.hair.color }, { 'details', 12 })
  H.eq(call('shopOpen', 5, 'barber').draft.step, 'details')
  H.ok(call('shopDraft', 5, 'barber', false))
  H.eq(call('shopOpen', 5, 'barber').draft, false)
end)

H.test('shops: a basket needs the place, a real look and one of the shop\'s steps', function()
  local e, w, call = server()
  H.eq({ call('shopDraft', 5, 'barber', 'x', 'hair') }, { false, 'failed' })
  H.ok(call('shopDraft', 5, 'barber', head(e), 'parents'))
  H.eq(call('shopOpen', 5, 'barber').draft.step, 'hair')
  w.pos = H.vec(50, 0, 0)
  H.eq({ call('shopDraft', 5, 'barber', head(e), 'hair') }, { false, 'far' })
end)

H.test('shops client: opens the creator in shop mode; pay sends the account, cancel ends the basket, far is told', function()
  local calls, notes, started = {}, {}, nil
  local e = H.new({ side = 'client', globals = { PlayerPedId = function() return 1 end, IsPedInAnyVehicle = function() return false end } })
  e.Config = { Locale = 'en', Shops = { barber = { blip = false, places = {} }, surgeon = { blip = false, places = {} } } }
  e.load('shared/locale.lua')
  e.load('shared/look.lua')
  local answer = { draft = { head = 'h', step = 'details' }, prices = { hair = 60, beard = 20 }, pay = { 'cash', 'bank' } }
  e.Bridge = {
    onReady = function() end,
    ui = {
      call = function(n, ...)
        calls[#calls + 1] = { n, ... }
        if n == 'shopOpen' then return answer, 'far' end
        if n == 'shopPay' then return true, 80 end
        return true
      end,
      notify = function(kind, key, ...) notes[#notes + 1] = { kind, key, ... } end,
    },
  }
  e.Menu = { isOpen = function() return false end, taken = function() return false end }
  e.Creator = { open = false, start = function(o) started = o return true end }
  e.load('client/shops.lua')
  H.ok(e.Shops.open('barber'))
  H.eq({ started.exit, started.draft.step, started.shop.kind, started.shop.services[1].key, started.shop.services[1].price, started.shop.services[1].hair[1], started.shop.services[3].price }, { true, 'details', 'barber', 'hair', 60, 'style', 0 })
  H.eq({ started.onSave('head', 'bank') }, { true, 80 })
  H.eq(calls[#calls], { 'shopPay', 'barber', 'head', 'bank' })
  H.eq(notes[1], { 'success', 'shop_paid', 80 })
  started.onClose(true)
  H.eq(calls[#calls][1], 'shopPay')
  started.onClose(false)
  H.eq(calls[#calls], { 'shopDraft', 'barber', false })
  answer = false
  H.eq(e.Shops.open('barber'), false)
  H.eq(notes[2], { 'error', 'shop_far' })
end)

local function ink(n, zone) return { collection = 'ink_overlays', name = n, zone = zone or '' } end

H.test('tattoos: each new tattoo costs its game price share, each removal the place price, and the zone comes from the list', function()
  local e, w, call = server()
  w.pos = H.vec(200, 0, 0)
  local saved = head(e)
  saved.tattoos = { ink('Old_Tat', 'ZONE_TORSO') }
  w.skin = e.json.encode(saved)
  local info = call('shopOpen', 5, 'tattoo')
  H.eq({ info.prices.percent, info.prices.remove, info.max, info.tattoos[1].name }, { 10, 100, 3, 'Old_Tat' })
  local to = head(e)
  to.tattoos = { ink('Ink_M_Arm'), ink('Ink_Any') }
  H.eq({ call('shopPay', 5, 'tattoo', to, 'cash') }, { true, 500 + 100 + 100 })
  local skin = e.json.decode(w.skin)
  H.eq({ skin.tattoos.ZONE_LEFT_ARM[1].hashMale, skin.tattoos.ZONE_HEAD[1].name, skin.tattoos.ZONE_TORSO, skin.hair.style }, { 'Ink_M_Arm', 'Ink_Any', nil, 4 })
  H.eq({ call('shopPay', 5, 'tattoo', to, 'cash') }, { true, 0 })
end)

H.test('tattoos: one not in the list, of the other body, a badge, or past the most is refused and nothing is charged', function()
  local e, w, call = server()
  w.pos = H.vec(200, 0, 0)
  for _, list in ipairs({ { ink('Made_Up') }, { ink('Ink_F_Back') }, { ink('Ink_Badge') }, { ink('Ink_Award') } }) do
    local to = head(e)
    to.tattoos = list
    H.eq({ call('shopPay', 5, 'tattoo', to, 'cash') }, { false, 'tattoo' })
  end
  local to = head(e)
  to.tattoos = { ink('Ink_M_Arm'), ink('Ink_Any'), ink('A_1'), ink('A_2') }
  H.eq({ call('shopPay', 5, 'tattoo', to, 'cash') }, { false, 'tattoo_max' })
  H.eq(#w.charged, 0)
end)

H.test('tattoo client: the parlour lists only shop tattoos of this body with their names and prices, and opens on the worn ones', function()
  local started
  local e = H.new({ side = 'client', files = { ['data/tattoos.json'] = '{"tattoos":[{"collection":"c","name":"Ink_M","zone":"ZONE_TORSO","type":"tattoo","gender":"m","label":"L1","cost":5000},{"collection":"c","name":"Ink_F","zone":"ZONE_TORSO","type":"tattoo","gender":"f","label":"L2","cost":10},{"collection":"c","name":"Award","zone":"ZONE_HEAD","type":"tattoo","gender":"","cost":0},{"collection":"c","name":"FM_M_Hair_001","zone":"ZONE_HEAD","type":"tattoo","gender":"m","label":"L3","cost":1},{"collection":"c","name":"Badge","zone":"ZONE_TORSO","type":"badge","gender":"","label":"L4","cost":1}]}' },
    globals = { PlayerPedId = function() return 1 end, IsPedInAnyVehicle = function() return false end, GetLabelText = function(k) return k == 'L1' and 'Skull' or 'NULL' end } })
  e.Config = { Locale = 'en', Shops = { barber = { places = {} }, surgeon = { places = {} }, tattoo = { places = {} } } }
  e.load('shared/locale.lua')
  e.load('shared/look.lua')
  local worn = { { collection = 'c', name = 'Old', zone = 'ZONE_TORSO' } }
  e.Bridge = { onReady = function() end, ui = { call = function(n) if n == 'shopOpen' then return { draft = false, prices = { percent = 10, remove = 250 }, pay = { 'cash' }, tattoos = worn, max = 50 } end end, notify = function() end } }
  e.Menu = { isOpen = function() return false end, taken = function() return false end }
  e.Ped = { gender = function() return 'm' end, catalogue = function() return e.json.decode(e.LoadResourceFile('purefx_wardrobe', 'data/tattoos.json')).tattoos end }
  e.Creator = { open = false, start = function(o) started = o return true end }
  e.load('client/shops.lua')
  H.ok(e.Shops.open('tattoo'))
  H.eq({ started.tattoos, started.shop.remove, started.shop.max, started.shop.services }, { worn, 250, 50, nil })
  H.eq(started.shop.catalogue, { { c = 'c', n = 'Ink_M', z = 'ZONE_TORSO', l = 'Skull', p = 500 } })
end)

H.test('fades: the barber charges for a new fade, and only a hair fade of this body passes, here and in the creator', function()
  local e, w, call = server()
  local to = head(e)
  to.fade = { collection = 'mp_overlays', name = 'FM_M_Hair_001_a' }
  H.eq({ call('shopPay', 5, 'barber', to, 'cash') }, { true, 20 })
  H.eq(e.json.decode(w.skin).tattoos.ZONE_HAIR[1].hashMale, 'FM_M_Hair_001_a')
  for _, bad in ipairs({ { collection = 'ink_overlays', name = 'Ink_M_Arm' }, { collection = 'mp_overlays', name = 'FM_F_Hair_001_a' }, { collection = 'x', name = 'Made_Up' } }) do
    to.fade = bad
    H.eq({ call('shopPay', 5, 'barber', to, 'cash') }, { false, 'fade' })
  end
  H.eq(#w.charged, 1)
  e.Starter = { needed = function() return true end }
  H.eq({ call('lookSave', 5, to) }, { false, 'fade' })
end)

H.test('shops client: a cancel right after the last change asks again until the draft is gone', function()
  local started, calls, busy = nil, {}, true
  local e = H.new({ side = 'client', globals = { PlayerPedId = function() return 1 end, IsPedInAnyVehicle = function() return false end } })
  e.Config = { Locale = 'en', Shops = {} }
  e.load('shared/look.lua')
  e.Bridge = { onReady = function() end, ui = { notify = function() end, call = function(n, kind, head)
    if n == 'shopOpen' then return { draft = false, prices = {}, pay = { 'cash' } } end
    calls[#calls + 1] = { e.now, kind, head }
    if busy then
      busy = false
      return false, 'busy'
    end
    return true
  end } }
  e.Menu = { taken = function() return false end }
  e.Creator = { start = function(o) started = o return true end }
  e.load('client/shops.lua')
  H.ok(e.Shops.open('barber'))
  e.spawn(started.onClose, false)
  e.advance(2000)
  H.eq({ #calls, calls[2][2], calls[2][3], calls[2][1] - calls[1][1] >= 500 }, { 2, 'barber', false, true })
  e.spawn(started.onClose, true)
  H.eq(#calls, 2)
end)

H.test('shops: another haircut under the old hair number is paid like any other, and one that is not paid is not saved', function()
  local e, w, call = server()
  local to = head(e)
  to.hair.coll, to.hair.li = 'mp_m_x', 5
  to.hair.color = to.hair.color + 1
  H.ok(call('shopPay', 5, 'barber', to, 'cash'))
  H.eq(e.json.decode(w.skin).hair.coll, nil)
  to.hair.style = to.hair.style + 1
  H.ok(call('shopPay', 5, 'barber', to, 'cash'))
  H.eq({ e.json.decode(w.skin).hair.coll, e.json.decode(w.skin).hair.li }, { 'mp_m_x', 5 })
  local paid = #w.charged
  to.hair.li = 6
  H.ok(call('shopPay', 5, 'barber', to, 'cash'))
  H.eq({ #w.charged, e.json.decode(w.skin).hair.li }, { paid + 1, 6 })
end)
