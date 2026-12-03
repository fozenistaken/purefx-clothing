local H = require('harness')
local W = require('pedworld')

local function new(over)
  local t = W.new({ motions = true, files = { 'ped', 'match', 'motion', 'dress' }, config = over })
  local e = t.e
  t.played, t.freed, t.dicts = {}, {}, {}
  e.DoesAnimDictExist = function(d) return d ~= 'gone' end
  e.RequestAnimDict = function(d) if d ~= 'slow' then t.dicts[d] = true end end
  e.HasAnimDictLoaded = function(d) return t.dicts[d] == true end
  e.RemoveAnimDict = function(d) t.freed[#t.freed + 1] = d end
  e.TaskPlayAnim = function(_, d, c, _, _, ms, flag) t.played[#t.played + 1] = { d, c, ms, flag } end
  for _, n in ipairs({ 'IsPedRagdoll', 'IsPedFalling', 'IsPedSwimming', 'IsPedClimbing', 'IsPedInAnyVehicle', 'IsEntityDead' }) do
    e[n] = function() return t.off == n end
  end
  return t, t.ped, e
end

local HAT = { hat = { 'pack_m1', 3, 0 } }

H.test('logging in puts the clothes on without a motion', function()
  local t, ped = new()
  t.worn(HAT)
  H.eq(ped.props[0], { 'Pack_M1', 3, 0 })
  H.eq(#t.played, 0)
end)

H.test('putting a piece on plays its motion, the piece shows at the set moment', function()
  local t, ped, e = new()
  local m = e.Config.Motions.hat.on
  t.worn({})
  t.worn(HAT)
  H.eq(t.played, { { m.dict, m.clip, m.time, m.walk and 48 or 0 } })
  e.advance(m.at - 1)
  H.eq(ped.props[0], nil)
  e.advance(1)
  H.eq(ped.props[0], { 'Pack_M1', 3, 0 })
  H.eq(t.freed, { m.dict })
end)

H.test('taking off plays the off motion, the piece goes at the set moment', function()
  local t, ped, e = new()
  local m = e.Config.Motions.hat.off
  t.worn(HAT)
  t.worn({})
  H.eq(t.played[1][2], m.clip)
  H.ok(ped.props[0])
  e.advance(m.at)
  H.eq(ped.props[0], nil)
end)

H.test('a slot with one motion uses it both ways', function()
  local t = new(function(c) c.Motions.hat = { on = { dict = 'a', clip = 'b', time = 500, at = 200, walk = true } } end)
  t.worn(HAT)
  t.worn({})
  H.eq(t.played[1], { 'a', 'b', 500, 48 })
end)

H.test('everything off plays one motion, the top', function()
  local t, ped, e = new()
  t.worn({ hat = { 'pack_m1', 3, 0 }, top = { 'pack_m1', 2, 1, 'auto', 0 } })
  t.worn({})
  H.eq(#t.played, 1)
  H.eq(t.played[1][2], (e.Config.Motions.top.off or e.Config.Motions.top.on).clip)
  e.advance(3000)
  H.eq(ped.props[0], nil)
  H.eq(ped.comps[11][2], 15)
end)

H.test('the same clothes again play nothing', function()
  local t = new()
  t.worn(HAT)
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  H.eq(#t.played, 0)
end)

H.test('two changes in a row end with the last clothes', function()
  local t, ped, e = new()
  t.worn({})
  t.worn(HAT)
  e.advance(50)
  t.worn({ hat = { 'pack_m1', 4, 0 } })
  e.advance(3000)
  H.eq(ped.props[0], { 'Pack_M1', 4, 0 })
end)

H.test('no motion in a vehicle, dead, in water, falling, down, climbing, busy or in the store', function()
  for _, why in ipairs({ 'IsPedInAnyVehicle', 'IsEntityDead', 'IsPedRagdoll', 'IsPedFalling', 'IsPedSwimming', 'IsPedClimbing' }) do
    local t, ped = new()
    t.worn({})
    t.off = why
    t.worn(HAT)
    H.eq(#t.played, 0, why)
    H.eq(ped.props[0], { 'Pack_M1', 3, 0 })
  end
  local t = new()
  t.worn({})
  t.busy = true
  t.worn(HAT)
  H.eq(#t.played, 0)
  t = new()
  t.worn({})
  t.e.Dress.hold(true)
  t.worn(HAT)
  H.eq(#t.played, 0)
end)

H.test('a uniform put on during the motion stays on', function()
  local t, ped, e = new()
  t.worn({})
  t.worn(HAT)
  e.Dress.uniform({ ['11'] = { '', 5, 0 } })
  e.advance(3000)
  H.eq(ped.props[0], nil)
end)

H.test('logging out during the motion puts nothing on', function()
  local t, ped, e = new()
  t.worn({})
  t.worn(HAT)
  t.all(t.unloaded)
  e.advance(3000)
  H.eq(ped.props[0], nil)
end)

H.test('a missing or slow animation never keeps the clothes off', function()
  for _, d in ipairs({ 'gone', 'slow' }) do
    local t, ped, e = new(function(c) c.Motions.hat = { on = { dict = d, clip = 'b', time = 500, at = 200 } } end)
    t.worn({})
    t.worn(HAT)
    e.advance(3000)
    H.eq(ped.props[0], { 'Pack_M1', 3, 0 }, d)
    H.eq(#t.played, 0)
  end
end)

H.test('motions off in the config or not set for a slot: at once', function()
  for _, f in ipairs({ function(c) c.Motions = false end, function(c) c.Motions.hat = nil end }) do
    local t, ped = new(f)
    t.worn({})
    t.worn(HAT)
    H.eq(ped.props[0], { 'Pack_M1', 3, 0 })
    H.eq(#t.played, 0)
  end
end)

H.test('every worn slot has a motion that changes the piece inside its time', function()
  local _, _, e = new()
  for _, s in ipairs(e.Config.WornSlots) do
    local m = e.Config.Motions[s.key]
    H.ok(m and m.on, s.key)
    for _, d in pairs(m) do H.ok(d.at > 0 and d.at <= d.time, s.key) end
  end
end)
