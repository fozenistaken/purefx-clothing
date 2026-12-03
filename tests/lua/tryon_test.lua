local H = require('harness')
local W = require('pedworld')

local function client(opts)
  local t = W.new({ files = { 'ped', 'match', 'motion', 'dress', 'camera', 'menu', 'store', 'rooms', 'screen', 'pack', 'tryon', 'live', 'api' }, data = opts and opts.data or {}, config = function(c)
    c.Stores = { { coords = H.vec(0, 0, 0), radius = 3.0 } }
    c.Rooms = {}
  end })
  local e = t.e
  t.other = { comps = {}, props = {} }
  t.exists, t.player, t.net = true, false, false
  e.DoesEntityExist = function(p) return p == t.ped.id or (p == 77 and t.exists) end
  e.IsPedAPlayer = function() return t.player end
  e.NetworkGetEntityIsNetworked = function() return t.net end
  local model = e.GetEntityModel
  e.GetEntityModel = function(p) return p == 77 and W.FEMALE or model(p) end
  local function both(name, kind, pick)
    local old = e[name]
    e[name] = function(p, i, ...)
      if p == 77 then
        pick(t.other[kind], i, ...)
        return
      end
      return old(p, i, ...)
    end
  end
  both('SetPedComponentVariation', 'comps', function(list, i, li, tex) list[i] = { '', li, tex } end)
  both('SetPedCollectionComponentVariation', 'comps', function(list, i, coll, li, tex) list[i] = { coll, li, tex } end)
  both('SetPedPropIndex', 'props', function(list, i, li, tex) list[i] = { '', li, tex } end)
  both('SetPedCollectionPropIndex', 'props', function(list, i, coll, li, tex) list[i] = { coll, li, tex } end)
  both('ClearPedProp', 'props', function(list, i) list[i] = nil end)
  local coll, loc, tex = e.GetPedDrawableVariationCollectionName, e.GetPedDrawableVariationCollectionLocalIndex, e.GetPedTextureVariation
  e.GetPedDrawableVariationCollectionName = function(p, c) if p == 77 then return (t.other.comps[c] or { '' })[1] end return coll(p, c) end
  e.GetPedDrawableVariationCollectionLocalIndex = function(p, c) if p == 77 then return (t.other.comps[c] or { '', 0 })[2] end return loc(p, c) end
  e.GetPedTextureVariation = function(p, c) if p == 77 then return (t.other.comps[c] or { '', 0, 0 })[3] end return tex(p, c) end
  e.invoker = 'panel'
  e.FreezeEntityPosition = function(_, on) t.frozen = on end
  e.callNui('ready')
  t.worn({ top = { 'pack_m1', 4, 0 }, hat = { 'pack_m1', 3, 1 } })
  function t.try(...) return e.ownExports.tryOn(...) end
  function t.film(...) return e.ownExports.tryOnCamera(...) end
  function t.look() return e.json.encode({ t.ped.comps[11], t.ped.comps[3], t.ped.comps[8], t.ped.comps[4] or 0, t.ped.props[0] or 0 }) end
  return t, e
end

local function top(li, over)
  local p = { g = 'm', cat = 'tops', coll = 'pack_m1', li = li, tex = 2 }
  for k, v in pairs(over or {}) do p[k] = v end
  return p
end

H.test('try-on: a top brings its arms and undershirt, and the own clothes come back as they were', function()
  local t, e = client()
  local before, sent, state = t.look(), #t.sentCalls, e.json.encode(e.Match.state)
  H.ok(t.try(top(2)))
  H.eq(t.ped.comps[11], { 'Pack_M1', 2, 2 })
  H.eq({ t.ped.comps[8][1], t.ped.comps[8][2] }, { 'pack_m2', 10 })
  H.eq({ t.ped.comps[3][1], t.ped.comps[3][2] }, { 'pack_m4', 3 })
  H.eq(t.ped.props[0], { 'Pack_M1', 3, 1 })
  H.ok(t.try(nil))
  H.eq(t.look(), before)
  H.eq({ #t.sentCalls, e.json.encode(e.Match.state) }, { sent, state })
end)

H.test('try-on: the next piece replaces the one before; a list is worn together', function()
  local t = client()
  t.try(top(2))
  H.ok(t.try({ g = 'm', cat = 'hats', coll = 'pack_m1', li = 9 }))
  H.eq({ t.ped.comps[11][2], t.ped.props[0][2] }, { 4, 9 })
  H.ok(t.try({ top(2), { key = 'm:pack_m1:p0:8' } }))
  H.eq({ t.ped.comps[11][2], t.ped.props[0][2] }, { 2, 8 })
  t.try(nil)
  H.eq({ t.ped.comps[11][2], t.ped.props[0][2] }, { 4, 3 })
  H.ok(t.try(nil))
end)

H.test('try-on: the undershirt that is asked for, and gloves take the hands away', function()
  local t = client()
  t.try(top(2, { shirt = 'none' }))
  H.eq({ t.ped.comps[8][2], t.ped.comps[3][2] }, { 15, 4 })
  t.try({ top(2, { shirt = 'bu', shirtTex = 1 }) })
  H.eq({ t.ped.comps[8][2], t.ped.comps[8][3], t.ped.comps[3][2] }, { 20, 1, 9 })
  t.try({ top(2), { g = 'm', cat = 'gloves', coll = 'pack_m3', li = 2 } })
  H.eq({ t.ped.comps[10][2], t.ped.comps[3][2] }, { 2, 2 })
  t.try(nil)
  H.eq(t.e.Match.state.glove, nil)
end)

H.test('try-on: the crop top as undershirt on a woman', function()
  local t = client({ data = { ['data/match_f.json'] = '{"tops":{"pack_f1:2":{"a":["",4],"s":{"t":["pack_f2",10],"c":["pack_f2",30]},"ta":["pack_f4",3],"ca":["pack_f4",12]}}}' } })
  H.ok(t.try({ g = 'f', cat = 'tops', coll = 'pack_f1', li = 2, shirt = 'crop', shirtTex = 1 }, 77))
  H.eq({ t.other.comps[8], t.other.comps[3][1], t.other.comps[3][2] }, { { 'pack_f2', 30, 1 }, 'pack_f4', 12 })
end)

H.test('try-on: hidden and job pieces too; wrong pieces and the wrong model are refused', function()
  local t, e = client()
  e.Live.putMany('piece', { ['m:pack_m1:11:2'] = { hidden = true } })
  H.ok(t.try(top(2)))
  H.ok(t.try(top(124)))
  t.try(nil)
  local before = t.look()
  for _, bad in ipairs({ 5, {}, 'x', top(-1), { top(1), 5 }, { top(1), top(1, { g = 'f' }) }, { key = 'x' } }) do H.eq({ t.try(bad) }, { false, 'piece' }) end
  local many = {}
  for i = 1, 21 do many[i] = top(1) end
  H.eq({ t.try(many) }, { false, 'piece' })
  H.eq({ t.try(top(1, { g = 'f' })) }, { false, 'model' })
  H.eq(t.look(), before)
end)

H.test('try-on: not while a menu of ours is open or no character is loaded', function()
  local t, e = client()
  t.isLoaded = false
  H.eq({ t.try(top(2)) }, { false, 'not_now' })
  t.isLoaded = true
  e.fire('purefx_wardrobe:open', 65535, 'store')
  H.eq({ t.try(top(2)) }, { false, 'not_now' })
  H.eq({ t.film({ category = 'tops' }) }, { false, 'not_now' })
end)

H.test('try-on: opening the store ends it before the store reads the clothes', function()
  local t, e = client()
  t.try(top(2))
  t.film({ category = 'tops' })
  e.fire('purefx_wardrobe:open', 65535, 'store')
  H.eq(t.ped.comps[11][2], 4)
  H.eq(e.ownExports.isOpen(), 'store')
  e.callNui('close')
  e.advance(500)
  H.ok(t.try(top(2)))
end)

H.test('try-on: clothes the server changes meanwhile are under it and stay after it', function()
  local t, e = client()
  t.try(top(2))
  t.worn({ top = { 'pack_m1', 3, 0 }, pants = { 'pack_m2', 7, 0 } })
  H.eq({ t.ped.comps[11][2], t.ped.comps[4][2], t.ped.props[0] }, { 2, 7, nil })
  e.fire('purefx_wardrobe:live', 65535, 'store', 'x', nil)
  t.try(nil)
  H.eq({ t.ped.comps[11][2], t.ped.comps[4][2] }, { 3, 7 })
end)

H.test('try-on: another script that redresses does not take it off, and works again after', function()
  local t, e = client()
  t.try(top(2))
  e.ownExports.redress()
  H.eq(t.ped.comps[11][2], 2)
  t.try(nil)
  t.ped.comps[11] = { '', 50, 0 }
  e.ownExports.redress()
  H.eq(t.ped.comps[11][2], 4)
end)

H.test('try-on: it ends with the script that started it, with ours, and when the character goes', function()
  local t, e = client()
  t.try(top(2))
  t.film({ category = 'tops' })
  e.fire('onResourceStop', '', 'other')
  H.eq({ t.ped.comps[11][2], t.frozen }, { 2, true })
  e.fire('onResourceStop', '', 'panel')
  H.eq({ t.ped.comps[11][2], t.frozen }, { 4, false })
  t.try(top(2))
  e.fire('onResourceStop', '', 'purefx_wardrobe')
  H.eq(t.ped.comps[11][2], 4)
  t.try(top(2))
  t.all(t.unloaded)
  H.eq(t.ped.comps[11][2], 4)
end)

H.test('try-on: a new ped model drops it without putting old clothes on the new ped', function()
  local t, e = client()
  t.try(top(2))
  t.film({ category = 'tops' })
  t.ped.comps[11] = { '', 60, 0 }
  for _, fn in ipairs(t.pedChanged) do fn() end
  H.eq({ t.ped.comps[11][2], t.frozen }, { 60, false })
  H.ok(t.try(nil))
  H.eq(t.ped.comps[11][2], 60)
  H.ok(e.Match.state.arm)
end)

H.test('try-on: on a local ped of the other model, from the bare body', function()
  local t = client()
  local before = t.look()
  H.ok(t.try({ g = 'f', cat = 'legs', coll = 'pack_f1', li = 6, tex = 1 }, 77))
  H.eq({ t.other.comps[4], t.other.comps[11], t.other.comps[3][2], t.other.comps[8][2] }, { { 'pack_f1', 6, 1 }, { '', 15, 0 }, 15, 14 })
  H.ok(t.try({ g = 'f', cat = 'shoes', coll = 'pack_f1', li = 2 }, 77))
  H.eq({ t.other.comps[4][2], t.other.comps[6][2] }, { 15, 2 })
  H.ok(t.try(nil, 77))
  H.eq(t.other.comps[6][2], 35)
  H.eq(t.look(), before)
  H.eq({ t.try(top(1), 77) }, { false, 'model' })
end)

H.test('try-on: never on another player, a networked ped or one that is gone', function()
  local t = client()
  local piece = { g = 'f', cat = 'legs', coll = 'pack_f1', li = 6 }
  t.player = true
  H.eq({ t.try(piece, 77) }, { false, 'ped' })
  t.player, t.net = false, true
  H.eq({ t.try(piece, 77) }, { false, 'ped' })
  t.net, t.exists = false, false
  H.eq({ t.try(piece, 77) }, { false, 'ped' })
  H.eq({ t.try(piece, 'x') }, { false, 'ped' })
  H.eq({ t.film({ ped = 77 }) }, { false, 'ped' })
  H.eq(next(t.other.comps), nil)
end)

H.test('try-on camera: on with the first view, whole body, closer, turned, off', function()
  local t, e = client()
  local moves, on, off = {}, 0, 0
  local move, start, stop = e.Camera.move, e.Camera.on, e.Camera.off
  e.Camera.move = function(d) moves[#moves + 1] = d move(d) end
  e.Camera.on = function(...) on = on + 1 start(...) end
  e.Camera.off = function(...) off = off + 1 stop(...) end
  H.ok(t.film({ stand = { x = 0.5, y = 0.5, h = 0.8, now = true } }))
  H.eq({ on, t.frozen, moves[1].stand.h }, { 1, true, 0.8 })
  H.ok(t.film({ category = 'shoes', tx = 0.3 }))
  H.eq({ on, moves[2].preset, moves[2].tx }, { 1, 'feet', 0.3 })
  H.ok(t.film({ turn = 10, zoom = -0.2, dx = 5 }))
  H.eq({ moves[3].turn, moves[3].zoom, moves[3].dx }, { 10, -0.2, 5 })
  H.eq({ t.film({ category = 'nope' }) }, { false, 'category' })
  H.eq({ t.film(5) }, { false, 'value' })
  H.ok(t.film(nil))
  H.eq({ off, t.frozen }, { 1, false })
  H.ok(t.film(nil))
  H.eq(off, 1)
end)

H.test('try-on camera: it follows the given ped and turns no ped', function()
  local t, e = client()
  local filmed, turned
  e.GetEntityCoords = function(p) filmed = p return H.vec(0, 0, 0) end
  t.film({ ped = 77, stand = { x = 0.5, y = 0.5, h = 0.8 } })
  e.SetEntityHeading = function(p) turned = p end
  local function seen(view)
    if view then t.film(view) end
    e.Camera.point(0, 0)
    return filmed
  end
  H.eq(seen({ ped = 77, turn = 5 }), 77)
  t.exists = false
  H.eq(seen(), t.ped.id)
  t.exists = true
  H.eq(seen({ turn = 5 }), t.ped.id)
  H.eq(seen({ ped = 77, turn = 5 }), 77)
  H.eq(turned, nil)
end)

H.test('options: the admin panel layout is picked like the store, and only known options answer', function()
  local _, e = client()
  H.eq({ e.ownExports.getOption('admin'), e.ownExports.getOption('store'), e.ownExports.getOption('nope'), e.ownExports.getOption() }, { 'window', 'catalogue', nil, nil })
  _, e = client({ data = { ['data/options.json'] = '{"admin":"sides"}' } })
  H.eq(e.ownExports.getOption('admin'), 'sides')
  _, e = client({ data = { ['data/options.json'] = '{"admin":"moon"}' } })
  H.eq(e.ownExports.getOption('admin'), 'window')
end)
