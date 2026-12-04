local H = require('harness')
local W = require('pedworld')

local function plane(axis, at)
  return function(a, b)
    local span = b[axis] - a[axis]
    if span == 0 then return nil end
    local t = (at - a[axis]) / span
    return t > 0 and t <= 1 and t or nil
  end
end

local function new()
  local t = W.new({ files = { 'camera' } })
  local e = t.e
  t.heading, t.walls, t.tests, t.open, t.most, t.slow = 0.0, {}, {}, 0, 0, 0
  e.GetEntityHeading = function() return t.heading end
  e.SetEntityHeading = function(_, h) t.heading = h end
  e.SetCamCoord = function(_, x, y, z) t.cam = H.vec(x, y, z) end
  e.SetCamFov = function(_, f) t.fov = f end
  e.PointCamAtCoord = function(_, x, y, z) t.aim = H.vec(x, y, z) end
  local function start(x1, y1, z1, x2, y2, z2, flags, entity)
    local a, b, best = { x = x1, y = y1, z = z1 }, { x = x2, y = y2, z = z2 }, nil
    for _, wall in pairs(t.walls) do
      local at = wall(a, b)
      if at and (not best or at < best) then best = at end
    end
    t.tests[#t.tests + 1] = { hit = best ~= nil, coords = best and H.vec(x1 + (x2 - x1) * best, y1 + (y2 - y1) * best, z1 + (z2 - z1) * best) or H.vec(0, 0, 0),
      flags = flags, entity = entity, polls = 0 }
    return #t.tests
  end
  e.StartExpensiveSynchronousShapeTestLosProbe = function(x1, y1, z1, x2, y2, z2, flags, entity)
    local h = start(x1, y1, z1, x2, y2, z2, flags, entity)
    t.tests[h].now = true
    return h
  end
  e.StartShapeTestCapsule = function(x1, y1, z1, x2, y2, z2, _, flags, entity)
    t.open = t.open + 1
    t.most = math.max(t.most, t.open)
    return start(x1, y1, z1, x2, y2, z2, flags, entity)
  end
  e.GetShapeTestResult = function(h)
    local x = t.tests[h]
    x.polls = x.polls + 1
    if not x.now and x.polls <= t.slow then return 1, true, H.vec(0, 0, 0) end
    if not x.now then t.open = t.open - 1 end
    if t.lost then return 0, true, H.vec(0, 0, 0) end
    return 2, x.hit and (t.numbers and 1 or true) or (t.numbers and 0 or false), x.coords
  end
  function t.dist()
    return math.sqrt(t.cam.x ^ 2 + t.cam.y ^ 2)
  end
  return t, e
end

local function near(got, want, what)
  if math.abs(got - want) > 0.03 then error(('%s: got %.3f, want %.3f'):format(what or 'value', got, want), 2) end
end

local FULL = 2.6 * math.cos(math.rad(4))

H.test('open ground: the normal place, the ped is not turned', function()
  local t, e = new()
  e.Camera.on()
  e.advance(500)
  near(t.dist(), FULL)
  near(t.fov, 40)
  H.eq(t.heading, 0.0)
end)

H.test('turning moves only the camera: the ped keeps its heading, so nobody else sees it', function()
  local t, e = new()
  e.Camera.on()
  e.advance(500)
  e.Camera.move({ turn = 90 })
  e.advance(4000)
  H.eq(t.heading, 0.0)
  near(t.dist(), FULL)
  near(t.cam.x, FULL, 'x')
  near(t.cam.y, 0.0, 'y')
end)

H.test('after several rounds the camera goes back the short way', function()
  local t, e = new()
  e.Camera.on()
  e.advance(500)
  for _ = 1, 10 do e.Camera.move({ turn = 73 }) e.advance(500) end
  e.advance(4000)
  local far = 0.0
  e.Camera.preset('full')
  for _ = 1, 400 do
    e.advance(16)
    far = math.max(far, math.abs(math.deg(math.atan(t.cam.x, t.cam.y))))
  end
  H.ok(far < 12.0)
end)

H.test('a wall in front: the ped turns to the first clear side', function()
  local t, e = new()
  t.walls.front = plane('y', 1.0)
  e.Camera.on()
  e.advance(500)
  H.eq(math.abs(t.heading) % 360, 90.0)
  near(t.dist(), FULL)
  near(t.fov, 40)
end)

H.test('walls all round: the longest side, closer and wider, never through the wall', function()
  local t, e = new()
  for name, p in pairs({ n = plane('y', 1.0), s = plane('y', -1.0), w = plane('x', -1.0), o = plane('x', 1.0) }) do t.walls[name] = p end
  e.Camera.on()
  e.advance(500)
  H.ok(math.abs(t.cam.x) < 1.0 and math.abs(t.cam.y) < 1.0)
  H.ok(t.dist() > 0.9, 'longest')
  H.ok(t.fov > 40 and t.fov <= 75)
end)

H.test('the camera is never nearer than half a metre and never wider than 75', function()
  local t, e = new()
  for name, p in pairs({ n = plane('y', 0.3), s = plane('y', -0.3), w = plane('x', -0.3), o = plane('x', 0.3) }) do t.walls[name] = p end
  e.Camera.on()
  e.advance(500)
  near(t.dist(), 0.5 * math.cos(math.rad(4)))
  near(t.fov, 75)
end)

H.test('something gets in the way later: in at once, back out slowly', function()
  local t, e = new()
  e.Camera.on()
  e.advance(500)
  t.walls.car = plane('y', 1.5)
  e.advance(4)
  H.ok(t.dist() < 1.5)
  t.walls.car = nil
  e.advance(4)
  H.ok(t.dist() < 1.8, 'no jump')
  e.advance(500)
  near(t.dist(), FULL)
  near(t.fov, 40)
end)

H.test('it looks for the world, vehicles and objects and ignores the ped', function()
  local t, e = new()
  e.Camera.on()
  e.advance(50)
  H.ok(#t.tests > 2)
  for _, x in ipairs(t.tests) do H.eq({ x.flags, x.entity }, { 1 + 2 + 16, 1 }) end
end)

H.test('a slow answer is waited for, one test at a time', function()
  local t, e = new()
  t.slow = 3
  e.Camera.on()
  e.advance(100)
  H.eq(t.most, 1)
end)

H.test('a lost test changes nothing', function()
  local t, e = new()
  t.lost = true
  t.walls.front = plane('y', 1.0)
  e.Camera.on()
  e.advance(200)
  near(t.dist(), FULL)
end)

H.test('hits given as 1 and 0 mean the same', function()
  local t, e = new()
  t.numbers = true
  e.Camera.on()
  e.advance(200)
  near(t.dist(), FULL)
  t.walls.car = plane('y', 1.5)
  e.advance(20)
  H.ok(t.dist() < 1.5)
end)

H.test('taking over from the creator keeps the ped as it stands', function()
  local t, e = new()
  t.walls.front = plane('y', 1.0)
  e.Camera.on(true)
  e.advance(500)
  H.eq(t.heading, 0.0)
  H.ok(t.cam.y < 1.0)
end)

H.test('closing stops the looking', function()
  local t, e = new()
  e.Camera.on()
  e.advance(50)
  e.Camera.off()
  e.advance(5)
  local n = #t.tests
  e.advance(200)
  H.eq(#t.tests, n)
end)

H.test('opening again starts without the old wall', function()
  local t, e = new()
  for name, p in pairs({ n = plane('y', 1.0), s = plane('y', -1.0), w = plane('x', -1.0), o = plane('x', 1.0) }) do t.walls[name] = p end
  e.Camera.on()
  e.advance(100)
  e.Camera.off()
  e.advance(5)
  t.walls = {}
  e.Camera.on()
  near(t.dist(), FULL)
end)

H.test('the ped stands where the menu wants it on the screen', function()
  local t, e = new()
  e.Camera.on()
  e.Camera.frame({ tx = 0.75 }, true)
  e.advance(300)
  local shift = 0.25 * 2 * 2.6 * math.tan(math.rad(20)) * 16 / 9
  near(t.cam.x, shift, 'camera')
  near(t.aim.x, shift, 'aim')
  near(t.cam.y, FULL, 'distance')
end)

H.test('a page says where the whole ped stands and how tall it is', function()
  local t, e = new()
  e.Camera.on()
  e.Camera.move({ stand = { x = 0.25, y = 0.5, h = 0.96, now = true } })
  e.advance(300)
  local dist = 2.0 / (2 * math.tan(math.rad(20)))
  near(t.cam.y, dist, 'distance')
  near(t.aim.z, -0.06, 'middle of the body')
  near(t.aim.x, -0.25 * 2 * dist * math.tan(math.rad(20)) * 16 / 9, 'aside')
  e.Camera.move({ stand = { x = 'a', y = 0.5, h = 0.5, now = true } })
  e.Camera.move({ stand = { x = 0.5, y = 0.5, h = 0.0, now = true } })
  e.advance(300)
  near(t.cam.y, dist, 'nonsense changes nothing')
end)

H.test('a close view keeps the ped beside the menu', function()
  local t, e = new()
  e.Camera.on()
  e.Camera.move({ preset = 'torso', tx = 0.75 })
  e.advance(4000)
  H.ok(t.aim.x > 0.1)
  e.Camera.move({ preset = 'torso' })
  e.advance(4000)
  near(t.aim.x, 0.0)
end)

H.test('a view from the side keeps the same rules', function()
  local t, e = new()
  e.Camera.on()
  e.Camera.frame({ yaw = 90.0 }, true)
  e.advance(300)
  near(t.cam.x, -FULL)
  near(t.cam.y, 0)
end)

H.test('a preset puts the ped back in the middle', function()
  local t, e = new()
  e.Camera.on()
  e.Camera.frame({ tx = 0.75, yaw = 30.0 }, true)
  e.Camera.preset('full')
  e.advance(2000)
  near(t.cam.x, 0)
end)

H.test('points beside the ped follow the view, not the breathing bones', function()
  local t, e = new()
  local asked
  e.GetScreenCoordFromWorldCoord = function(x, y, z) asked = { x, y, z } return true, 0.25, 0.75 end
  e.Camera.on()
  H.eq(e.Camera.point(0.3, 0.6), { 0.25, 0.75 })
  near(asked[1], -0.3)
  near(asked[2], 0)
  near(asked[3], 0.6)
  e.GetScreenCoordFromWorldCoord = function() return false end
  H.eq(e.Camera.point(0, 0), nil)
end)

H.test('people between the camera and the ped are hidden for this player only', function()
  local t, e = new()
  local places = { [1] = H.vec(0, 0, 0), [7] = H.vec(0.2, 1.2, 0), [8] = H.vec(3, 1, 0), [9] = H.vec(0, -1, 0), [10] = H.vec(0, 4, 0) }
  e.GetGamePool = function() return { 1, 7, 8, 9, 10 } end
  e.GetEntityCoords = function(p) return places[p] end
  local hidden = {}
  e.SetEntityLocallyInvisible = function(p) hidden[p] = (hidden[p] or 0) + 1 end
  e.Camera.on()
  e.advance(100)
  H.ok(hidden[7] > 50, 'every frame')
  H.eq({ hidden[1], hidden[8], hidden[9], hidden[10] }, {})
  e.Camera.off()
  e.advance(5)
  local n = hidden[7]
  e.advance(100)
  H.eq(hidden[7], n)
end)

H.test('a light at the camera only at night', function()
  local t, e = new()
  local lit, hour = 0, 12
  e.GetClockHours = function() return hour end
  e.DrawLightWithRange = function(x) H.eq(x, t.cam.x) lit = lit + 1 end
  e.Camera.on()
  e.advance(300)
  H.eq(lit, 0)
  hour = 23
  e.advance(300)
  H.ok(lit > 100)
  hour = 5
  e.advance(300)
  lit = 0
  e.advance(50)
  H.ok(lit > 20)
end)

H.test('a still camera is not told again, and reads the ped once a frame', function()
  local t, e = new()
  e.Camera.on()
  e.advance(3000)
  local told, peds = 0, 0
  local set, find = e.SetCamCoord, e.PlayerPedId
  e.SetCamCoord = function(...) told = told + 1 return set(...) end
  e.PointCamAtCoord = function() told = told + 1 end
  e.SetCamFov = function() told = told + 1 end
  e.PlayerPedId = function() peds = peds + 1 return find() end
  e.advance(500)
  H.eq(told, 0)
  H.ok(peds <= 500, peds .. ' ped lookups in 500 frames')
  e.Camera.move({ turn = 30 })
  e.advance(50)
  H.ok(told > 0, 'a turn moves it again')
end)
