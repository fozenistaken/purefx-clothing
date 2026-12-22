local H = require('harness')
local W = require('pedworld')

local CROPS = [[{"tops":{"pack_f1:2":{"a":["",4],"s":{"t":["pack_f2",10],"b":["pack_f2",20],"c":["pack_f2",30]},"ta":["pack_f4",3],"ba":["pack_f4",9],"ca":["pack_f4",12]},
  "pack_f1:3":{"a":["",5],"s":{"t":["pack_f2",11]},"ta":["pack_f4",6]},"pack_f1:4":{"a":["",6],"s":{"c":["pack_f2",31]}},"pack_f1:30":{"a":["",4],"s":{"t":["pack_f2",10],"c":["pack_f2",32]},"ta":["pack_f4",3]}}}]]

local function new(over, data)
  local t = W.new({ files = { 'ped', 'match', 'motion', 'dress' }, config = over, data = data })
  return t, t.ped, t.e
end

H.test('worn clothes go on, collection names as the game spells them', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 2, 1, 'auto', 0 }, hat = { 'pack_m1', 3, 0 } })
  H.eq(ped.comps[11], { 'Pack_M1', 2, 1 })
  H.eq(ped.props[0], { 'Pack_M1', 3, 0 })
end)

H.test('empty slots get the bare drawables and props come off', function()
  local t, ped = new()
  ped.props[0] = { '', 4, 0 }
  t.worn({})
  H.eq(ped.props[0], nil)
  H.eq({ ped.comps[4][2], ped.comps[6][2], ped.comps[11][2] }, { 61, 34, 15 })
end)

H.test('no top: the bare torso arms, male and female', function()
  local t, ped = new()
  ped.comps[3] = { 'pack_m4', 50, 0 }
  t.worn({})
  H.eq(ped.comps[3], { '', 15, 0 })
  ped.model = W.FEMALE
  ped.comps[3] = { 'pack_f1', 8, 0 }
  t.worn({})
  H.eq({ ped.comps[11][2], ped.comps[3][1], ped.comps[3][2] }, { 15, '', 15 })
end)

H.test('the top brings its T-shirt and the arms for it', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'auto', 1 } })
  H.eq(ped.comps[8], { 'pack_m2', 10, 1 })
  H.eq({ ped.comps[3][1], ped.comps[3][2] }, { 'pack_m4', 3 })
end)

H.test('button-up, none, and a top without one', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'bu', 0 } })
  H.eq({ ped.comps[8][2], ped.comps[3][2] }, { 20, 9 })
  t.worn({ top = { 'pack_m1', 2, 0, 'none', 0 } })
  H.eq({ ped.comps[8][1], ped.comps[8][2], ped.comps[3][2] }, { '', 15, 4 })
  t.worn({ top = { 'pack_m1', 4, 0, 'bu', 0 } })
  H.eq({ ped.comps[8][2], ped.comps[3][2] }, { 15, 6 })
end)

H.test('a button-up asked for on a top that only has a T-shirt is none', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 3, 0, 'bu', 0 } })
  H.eq({ ped.comps[8][1], ped.comps[8][2] }, { '', 15 })
end)

local function woman(data)
  local t, ped, e = new(nil, { ['data/match_f.json'] = CROPS, ['data/script_data.json'] = data })
  ped.model = W.FEMALE
  local function wear(li, shirt, tex)
    t.worn({ top = { 'pack_f1', li, 0, shirt, tex or 0 } })
    return { ped.comps[8][1], ped.comps[8][2], ped.comps[8][3], ped.comps[3][1], ped.comps[3][2] }
  end
  return wear, ped, e
end

H.test('a crop top as undershirt brings its own arms and colour', function()
  local wear, ped, e = woman()
  H.eq(wear(2, 'crop', 1), { 'pack_f2', 30, 1, 'pack_f4', 12 })
  H.eq(wear(2, 'auto'), { 'pack_f2', 10, 0, 'pack_f4', 3 })
  H.eq(wear(2, 'bu'), { 'pack_f2', 20, 0, 'pack_f4', 9 })
  H.eq(e.Match.auto(ped.id).hasCrop, true)
end)

H.test('a crop top without own arms takes the arms of the top', function()
  local wear = woman()
  H.eq(wear(30, 'crop'), { 'pack_f2', 32, 0, '', 4 })
end)

H.test('a crop top asked for on a top without one is none, with data that has no crop tops too', function()
  local wear, ped, e = woman()
  H.eq(wear(3, 'crop'), { '', e.Config.NoUndershirt.f, 0, '', 5 })
  H.eq(e.Match.auto(ped.id).hasCrop, false)
  local t, man = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'crop', 0 } })
  H.eq({ man.comps[8][1], man.comps[8][2], t.e.Match.auto(man.id).hasCrop }, { '', 15, false })
end)

H.test('a top with only a crop top: automatic puts none on, crop works', function()
  local wear, ped, e = woman()
  H.eq(wear(4, 'auto'), { '', e.Config.NoUndershirt.f, 0, '', 6 })
  H.eq(wear(4, 'tee')[1], '')
  H.eq(wear(4, 'crop')[2], 31)
  H.ok(e.Match.auto(ped.id))
end)

H.test('the app may pick the crop top for a top', function()
  local wear = woman('{"pieces":{"f:pack_f1:11:2":{"shirt":"crop"}}}')
  H.eq(wear(2, 'auto'), { 'pack_f2', 30, 0, 'pack_f4', 12 })
end)

H.test('arms picked by hand lose and get their hands with the gloves', function()
  local t, ped, e = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'none', 0 } })
  e.Match.state.arm = 'manual'
  e.Match.state.glove = { 'pack_m3', 2, 0 }
  e.Match.auto(1)
  H.eq({ ped.comps[3][1], ped.comps[3][2] }, { 'pack_m4', 1 })
  e.Match.state.glove = nil
  e.Match.auto(1)
  H.eq({ ped.comps[3][1], ped.comps[3][2] }, { '', 4 })
end)

H.test('an optional T-shirt stays off on Auto', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 3, 0, 'auto', 0 } })
  H.eq({ ped.comps[8][1], ped.comps[8][2], ped.comps[3][2] }, { '', 15, 5 })
  t.worn({ top = { 'pack_m1', 3, 0, 'tee', 0 } })
  H.eq(ped.comps[8][2], 11)
end)

H.test('arms and undershirt chosen in the app win', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 30, 0, 'auto', 0 } })
  H.eq({ ped.comps[8][1], ped.comps[8][2] }, { '', 15 })
  H.eq({ ped.comps[3][1], ped.comps[3][2] }, { '', 2 })
  t.worn({ top = { 'pack_m1', 30, 0, 'tee', 0 } })
  H.eq({ ped.comps[8][2], ped.comps[3][2] }, { 10, 2 })
end)

H.test('with gloves on, the arms are their copy without hands', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'none', 0 }, gloves = { 'pack_m3', 2, 1 } })
  H.eq({ ped.comps[10][1], ped.comps[10][2] }, { 'pack_m3', 2 })
  H.eq({ ped.comps[3][1], ped.comps[3][2] }, { 'pack_m4', 1 })
  t.worn({ top = { 'pack_m1', 2, 0, 'none', 0 } })
  H.eq({ ped.comps[3][1], ped.comps[3][2] }, { '', 4 })
end)

H.test('gloves that keep the hands leave the arms alone', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'none', 0 }, gloves = { 'pack_m3', 4, 0 } })
  H.eq({ ped.comps[3][1], ped.comps[3][2] }, { '', 4 })
end)

H.test('a badge is not taken off by empty gloves', function()
  local t, ped = new()
  t.worn({ decal = { 'pack_m1', 9, 0 } })
  H.eq(ped.comps[10], { 'Pack_M1', 9, 0 })
end)

H.test('only the server may say what is worn', function()
  local t, ped, e = new()
  e.fire('purefx_wardrobe:worn', '', { hat = { 'pack_m1', 3, 0 } })
  H.eq(ped.props[0], nil)
  e.fire('purefx_wardrobe:worn', 65535, 'x')
  H.eq(t.e.ownExports.worn(), nil)
end)

H.test('another ped model is left alone', function()
  local t, ped = new()
  ped.model = 5
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  H.eq(ped.props[0], nil)
end)

H.test('a login asks for the clothes', function()
  local t = new()
  local before = t.called('worn')
  t.all(t.loaded)
  H.eq(t.called('worn'), before + 1)
end)

H.test('a resource restart asks for the clothes of a player who is already in', function()
  H.eq((new()).called('worn'), 1)
end)

local function overwrite(ped)
  ped.comps[11] = { '', 99, 0 }
  ped.props[0] = nil
end

H.test('a creator that puts its look on after ours is corrected after the login', function()
  local t, ped = new()
  t.all(t.loaded)
  t.worn({ top = { 'pack_m1', 2, 0, 'auto', 0 }, hat = { 'pack_m1', 3, 0 } })
  for _, at in ipairs({ 1000, 2000, 3000 }) do
    overwrite(ped)
    t.e.advance(at + 10)
    H.eq(ped.comps[11][1], 'Pack_M1', 'after ' .. at)
    H.ok(ped.props[0])
  end
  overwrite(ped)
  t.e.advance(60000)
  H.eq(ped.comps[11][2], 99)
end)

H.test('the checks after a login do not dress again when nothing changed', function()
  local t, ped, e = new()
  t.all(t.loaded)
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  local n, set = 0, e.SetPedCollectionPropIndex
  e.SetPedCollectionPropIndex = function(...)
    n = n + 1
    set(...)
  end
  e.advance(10000)
  H.eq(n, 0)
  H.ok(ped.props[0])
end)

H.test('a hat the creator put on comes off after the login', function()
  local t, ped = new()
  t.worn({})
  ped.props[0] = { '', 7, 0 }
  t.e.advance(10000)
  H.eq(ped.props[0], nil)
end)

H.test('a changed ped and an applied look dress again', function()
  local t, ped = new()
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  t.e.advance(20000)
  ped.props[0] = nil
  t.all(t.pedChanged)
  t.e.advance(500)
  H.ok(ped.props[0])
  ped.props[0] = nil
  t.all(t.applied)
  t.e.advance(500)
  H.ok(ped.props[0])
end)

H.test('a uniform stays on through all of that and comes back on a new ped', function()
  local t, ped, e = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'auto', 0 } })
  e.Dress.uniform({ ['11'] = { 'pack_m1', 124, 0 }, ['p0'] = { 'pack_m1', 94, 0 } })
  H.eq(ped.comps[11][2], 124)
  e.advance(10000)
  H.eq(ped.comps[11][2], 124)
  ped.comps[11] = { '', 0, 0 }
  t.all(t.pedChanged)
  e.advance(500)
  H.eq(ped.comps[11][2], 124)
  e.Dress.civil()
  H.eq(ped.comps[11][2], 2)
  H.eq(ped.props[0], nil)
end)

H.test('a login starts in civilian clothes', function()
  local t, ped, e = new()
  e.Dress.uniform({ ['11'] = { 'pack_m1', 124, 0 } })
  t.all(t.loaded)
  t.worn({ top = { 'pack_m1', 2, 0, 'auto', 0 } })
  H.eq(ped.comps[11][2], 2)
end)

H.test('nothing is dressed while a menu tries things on', function()
  local t, ped, e = new()
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  e.Dress.hold(true)
  ped.props[0] = nil
  t.all(t.pedChanged)
  e.advance(500)
  H.eq(ped.props[0], nil)
  e.Dress.hold(false)
  e.Dress.again()
  H.ok(ped.props[0])
end)

H.test('a character switch forgets the clothes', function()
  local t, _, e = new()
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  t.all(t.unloaded)
  H.eq(e.ownExports.worn(), nil)
end)

H.test('using the item sends only the slot number', function()
  local t, _, e = new()
  e.spawn(e.ownExports.useClothing, nil, { slot = 4, metadata = { uid = 'x' } })
  H.eq(t.sentCalls[#t.sentCalls], { 'wear', 4 })
  e.spawn(e.ownExports.useClothing, nil, nil)
  e.spawn(e.ownExports.useClothing, nil, { slot = 'x' })
  H.eq(t.called('wear'), 1)
end)

H.test('no changing clothes while down', function()
  local t, _, e = new()
  t.busy = true
  e.spawn(e.ownExports.useClothing, nil, { slot = 4 })
  H.eq(t.called('wear'), 0)
  H.eq(t.notes[1][2], 'not_now')
end)

H.test('the client exports keep their names', function()
  local _, _, e = new()
  for _, n in ipairs({ 'useClothing', 'redress', 'worn', 'slots' }) do H.ok(e.ownExports[n], n) end
  H.eq(e.ownExports.slots()[9].key, 'top')
end)

H.test('the look of the ped can be read and put back', function()
  local t, ped, e = new()
  ped.comps[11] = { 'Pack_M1', 7, 2 }
  ped.props[1] = { '', 5, 1 }
  local look = e.Ped.look()
  H.eq(look['11'], { 'Pack_M1', 7, 2 })
  H.eq(look['p1'], { '', 5, 1 })
  H.eq(look['p0'], { '', -1, 0 })
  H.eq(look['0'], nil)
  ped.comps[11] = { '', 0, 0 }
  ped.props[0] = { '', 1, 0 }
  e.Ped.putLook(look)
  H.eq(ped.comps[11], { 'Pack_M1', 7, 2 })
  H.eq(ped.props[0], nil)
  H.ok(t)
end)

H.test("a worn piece of the game is set by its number in the game's own collection, never by the number across all packs", function()
  local t, ped, e = new()
  local global = {}
  local comp, prop = e.SetPedComponentVariation, e.SetPedPropIndex
  e.SetPedComponentVariation = function(p, c, li, tex) global['c' .. c] = li comp(p, c, li, tex) end
  e.SetPedPropIndex = function(p, a, li, tex) global['p' .. a] = li prop(p, a, li, tex) end
  t.worn({ top = { '', 900, 0, 'auto', 0 }, hat = { '', 700, 0 }, pants = { '', 5, 1 } })
  H.eq({ global.c11, global.p0, global.c4 }, {})
  H.eq({ ped.comps[11], ped.props[0], ped.comps[4] }, { { '', 900, 0 }, { '', 700, 0 }, { '', 5, 1 } })
  t.worn({})
  H.eq({ global.c4, global.c6, global.c11 }, { 61, 34, 15 }, 'the empty slots of the config count through the whole game')
end)

H.test('a top without fit data never keeps the arms or undershirt of the top before it', function()
  local t, ped, e = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'auto', 1 } })
  H.eq({ ped.comps[3][1], ped.comps[3][2], ped.comps[8][2] }, { 'pack_m4', 3, 10 })
  t.worn({ top = { 'pack_m1', 90, 0, 'auto', 0 } })
  H.eq({ ped.comps[3][1], ped.comps[3][2], ped.comps[8][1], ped.comps[8][2] }, { '', 15, '', 15 })
  ped.comps[3] = { 'pack_m4', 50, 0 }
  t.worn({ top = { 'pack_m1', 91, 0, 'auto', 0 } })
  H.eq({ ped.comps[3][1], ped.comps[3][2] }, { '', 15 })
  local info = e.Match.auto(ped.id)
  H.eq({ info.known, info.unfitted }, { false, true })
end)

H.test('clothes sent before the bridge is built go on once it is ready, without an error', function()
  local t = W.new({ files = { 'ped', 'match', 'motion', 'dress' }, motions = true, late = true })
  t.e.fire('purefx_wardrobe:worn', 65535, { top = { 'pack_m1', 3, 0, 'auto', 0 } })
  t.e.fire('purefx_wardrobe:worn', 65535, { top = { 'pack_m1', 2, 1, 'auto', 0 } })
  t.e.advance(100)
  H.eq(t.ped.comps[11], nil)
  t.e.DoesAnimDictExist = function() return false end
  t.go()
  t.e.advance(5000)
  H.eq(t.ped.comps[11], { 'Pack_M1', 2, 1 })
end)

H.test('a burst of wardrobe requests is merged: one at a time, 250 ms apart, nobody gets data from before their own request', function()
  local t, _, e = new()
  local n, starts = 0, {}
  t.callWait = 50
  t.answer.wardrobe = function() n = n + 1 starts[n] = e.now return { n = n } end
  local got = {}
  for i = 1, 3 do e.spawn(function() got[i] = e.Dress.wardrobe().n end) e.advance(10) end
  e.advance(2000)
  H.eq(n, 2)
  H.eq(got, { 1, 2, 2 })
  H.ok(starts[2] - starts[1] >= 250)
end)

local FITTED = {
  ['data/match_m.json'] = [[{"tops":{"pack_m1:2":{"a":["purefx_arms_m3",7],"s":{"t":["purefx_shirts_m1",10],"b":["purefx_shirts_m1",20]},"ta":["purefx_arms_m3",8],"ba":["purefx_arms_m3",9]},
    "pack_m1:5":{"a":["",4]}}}]],
  ['data/handless_m.json'] = '{"purefx_arms_m3:8":["purefx_shirts_m1",1],":4":["purefx_shirts_m1",2]}',
  ['data/script_data.json'] = '{"pieces":{"m:pack_m1:11:6":{"arm":"m:purefx_arms_m3:3:30"}}}',
}

local function uniformOn(look, data)
  local t, ped, e = new(nil, data or FITTED)
  t.worn({ top = { 'pack_m1', 5, 0, 'none', 0 } })
  e.Dress.uniform(look)
  local function on() return { ped.comps[3][1], ped.comps[3][2], ped.comps[8][1], ped.comps[8][2] } end
  return on, ped, e, t
end

H.test('uniform: an arm slot a new fit left empty is worn as the arm the top has now', function()
  local on, ped, e, t = uniformOn({ ['11'] = { 'pack_m1', 2, 0 }, ['3'] = { 'purefx_arms_m3', 3, 0 }, ['8'] = { 'purefx_shirts_m1', 10, 1 } })
  H.eq(on(), { 'purefx_arms_m3', 8, 'purefx_shirts_m1', 10 })
  H.eq(ped.comps[8][3], 1)
  ped.comps[3] = { '', 0, 0 }
  t.all(t.pedChanged)
  e.advance(500)
  H.eq(on(), { 'purefx_arms_m3', 8, 'purefx_shirts_m1', 10 })
  H.eq(uniformOn({ ['11'] = { 'pack_m1', 2, 0 }, ['3'] = { 'purefx_arms_m3', 3, 0 }, ['8'] = { 'purefx_shirts_m1', 20, 0 } })(), { 'purefx_arms_m3', 9, 'purefx_shirts_m1', 20 })
  H.eq(uniformOn({ ['11'] = { 'pack_m1', 2, 0 }, ['3'] = { 'purefx_arms_m3', 3, 0 }, ['8'] = { '', 15, 0 } })(), { 'purefx_arms_m3', 7, '', 15 })
end)

H.test('uniform: an empty arm without hands comes back without hands under the gloves, an empty undershirt as the one of the top', function()
  H.eq(uniformOn({ ['11'] = { 'pack_m1', 2, 0 }, ['3'] = { 'purefx_shirts_m1', 40, 0 }, ['8'] = { 'purefx_shirts_m1', 10, 0 }, ['10'] = { 'pack_m3', 2, 0 } })(), { 'purefx_shirts_m1', 1, 'purefx_shirts_m1', 10 })
  H.eq(uniformOn({ ['11'] = { 'pack_m1', 2, 0 }, ['3'] = { 'purefx_arms_m3', 8, 0 }, ['8'] = { 'purefx_shirts_m1', 77, 0 } })(), { 'purefx_arms_m3', 8, 'purefx_shirts_m1', 10 })
end)

H.test('uniform: arms that still exist, arms of other packs, and arms without fit data stay as saved', function()
  local function arm(coll, li, data) return uniformOn({ ['11'] = { 'pack_m1', 2, 0 }, ['3'] = { coll, li, 0 }, ['8'] = { '', 15, 0 } }, data)()[2] end
  H.eq({ arm('purefx_arms_m3', 9), arm('purefx_arms_m3', 30), arm('PureFX_Arms_m3', 7), arm('pack_m4', 50), arm('', 2) }, { 9, 30, 7, 50, 2 })
  H.eq(arm('purefx_arms_m3', 3, { ['data/match_m.json'] = '{}' }), 3)
end)

H.test('uniform: arms and undershirt it does not name are the ones of its top', function()
  H.eq(uniformOn({ ['11'] = { 'pack_m1', 2, 0 } })(), { 'purefx_arms_m3', 8, 'purefx_shirts_m1', 10 })
  H.eq(uniformOn({ ['p0'] = { 'pack_m1', 3, 0 } })(), { '', 4, '', 15 })
end)
