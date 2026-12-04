Camera = {}

local FOV, WIDEST, EASE, BLEND = 40.0, 75.0, 0.12, 400
local SOLID = 1 + 2 + 16
local NEAREST, GAP, THICK = 0.5, 0.2, 0.15
local CARE, CLOSE = 250, 0.7
local NIGHT, DAY = 20, 6
local TALL, MIDDLE = 1.92, -0.06
local SIDES = { 0, 30, -30, 60, -60, 90, -90, 120, -120, 150, -150, 180 }

local SETTLED = 0.0001

local cam, test, who
local free, show = math.huge, 0.0
local at = { yaw = 0.0, pitch = 4.0, dist = 2.6, height = 0.0, tx = 0.5 }
local goal = { yaw = 0.0, pitch = 4.0, dist = 2.6, height = 0.0, tx = 0.5 }
local inWay, dark = {}, false
local ped, pedAt, pedHeading, aspect = 0, { x = 0.0, y = 0.0, z = 0.0 }, 0.0, 16 / 9
local written = {}

local function me() return who and DoesEntityExist(who) and who or PlayerPedId() end

-- The ped, where it stands and where it faces, read once per frame; everything below works from these.
local function snap()
  ped = me()
  pedAt, pedHeading = GetEntityCoords(ped), GetEntityHeading(ped)
end

local function focus()
  return pedAt.x, pedAt.y, pedAt.z + at.height
end

local function aside(dist)
  local h = math.rad(pedHeading + at.yaw)
  local shift = (at.tx - 0.5) * 2 * dist * math.tan(math.rad(FOV / 2)) * aspect
  return math.cos(h) * shift, math.sin(h) * shift
end

local function spot(yaw, dist, sx, sy)
  local x, y, z = focus()
  local h, pitch = math.rad(pedHeading + yaw), math.rad(at.pitch)
  return x - math.sin(h) * dist * math.cos(pitch) + (sx or 0), y + math.cos(h) * dist * math.cos(pitch) + (sy or 0), z + dist * math.sin(pitch)
end

local function freeUpTo(state, hit, coords)
  if state ~= 2 then return nil end
  if hit ~= true and hit ~= 1 then return math.huge end
  local x, y, z = focus()
  local dx, dy, dz = coords.x - x, coords.y - y, coords.z - z
  return math.max(NEAREST, math.sqrt(dx * dx + dy * dy + dz * dz) - GAP)
end

local function look()
  if test then
    local state, hit, coords = GetShapeTestResult(test)
    if state == 1 then return end
    test = nil
    free = freeUpTo(state, hit, coords) or free
  end
  local x, y, z = focus()
  local tx, ty, tz = spot(at.yaw, at.dist + GAP, aside(at.dist + GAP))
  test = StartShapeTestCapsule(x, y, z, tx, ty, tz, THICK, SOLID, ped, 4)
end

local function faceClearSide()
  local p = ped
  local x, y, z = focus()
  local best, bestFree = 0, -1.0
  for _, side in ipairs(SIDES) do
    local tx, ty, tz = spot(side, at.dist + GAP)
    local room = freeUpTo(GetShapeTestResult(StartExpensiveSynchronousShapeTestLosProbe(x, y, z, tx, ty, tz, SOLID, p, 4))) or math.huge
    if room > bestFree then best, bestFree = side, room end
    if room >= at.dist then break end
  end
  free = bestFree
  if best ~= 0 then
    SetEntityHeading(p, (GetEntityHeading(p) + best) % 360.0)
    snap()
  end
end

local function changed(key, v)
  local old = written[key]
  if old and math.abs(old - v) < SETTLED then return false end
  written[key] = v
  return true
end

-- The camera keeps what it was given, so it is only told again when a value really changed.
local function place()
  local limit = math.min(at.dist, free)
  show = limit < show and limit or show + (limit - show) * EASE
  if math.abs(limit - show) < SETTLED then show = limit end
  local sx, sy = aside(at.dist)
  local cx, cy, cz = spot(at.yaw, show, sx, sy)
  local x, y, z = focus()
  local moved = changed('cx', cx)
  moved = changed('cy', cy) or moved
  moved = changed('cz', cz) or moved
  if moved then SetCamCoord(cam, cx, cy, cz) end
  local aimed = changed('ax', x + sx)
  aimed = changed('ay', y + sy) or aimed
  aimed = changed('az', z) or aimed
  if aimed then PointCamAtCoord(cam, x + sx, y + sy, z) end
  if dark then DrawLightWithRange(cx, cy, cz, 255, 255, 255, 4.0, 1.0) end
  local wide = math.deg(2 * math.atan(math.tan(math.rad(FOV / 2)) * at.dist / show))
  local fov = math.max(FOV, math.min(WIDEST, wide))
  if changed('fov', fov) then SetCamFov(cam, fov) end
end

local function between(p, c, x, y, z)
  local o = GetEntityCoords(p)
  local dx, dy, dz = x - c.x, y - c.y, z - c.z
  local t = ((o.x - c.x) * dx + (o.y - c.y) * dy + (o.z - c.z) * dz) / math.max(0.01, dx * dx + dy * dy + dz * dz)
  if t < 0.05 or t > 1.1 then return false end
  local ex, ey = o.x - c.x - dx * t, o.y - c.y - dy * t
  return ex * ex + ey * ey < CLOSE * CLOSE
end

local function care()
  local hour = GetClockHours()
  dark = hour >= NIGHT or hour < DAY
  aspect = GetAspectRatio(false)
  local found, c = {}, pedAt
  local x, y, z = spot(at.yaw, show, aside(at.dist))
  for _, p in ipairs(GetGamePool('CPed')) do
    if between(p, c, x, y, z) then found[#found + 1] = p end
  end
  inWay = found
end

function Camera.frame(f, now)
  for k, v in pairs(f) do goal[k] = v end
  if now then
    for k, v in pairs(goal) do at[k] = v end
    show = math.min(at.dist, free)
  end
end

function Camera.point(right, up)
  local c, h = GetEntityCoords(me()), math.rad(GetEntityHeading(me()) + at.yaw)
  local ok, x, y = GetScreenCoordFromWorldCoord(c.x - math.cos(h) * right, c.y - math.sin(h) * right, c.z + up)
  return ok and { x, y } or nil
end

local function share(v, low, high)
  return type(v) == 'number' and v >= low and v <= high and v or nil
end

function Camera.stand(d)
  local x, y, h = share(d.x, 0.0, 1.0), share(d.y, 0.0, 1.0), share(d.h, 0.1, 1.5)
  if not x or not y or not h then return end
  local seen = TALL / h
  Camera.frame({ tx = x, yaw = 0.0, pitch = 0.0, dist = seen / (2 * math.tan(math.rad(FOV / 2))), height = MIDDLE + (y - 0.5) * seen }, d.now == true)
end

function Camera.preset(name, tx)
  local pr = Config.Cameras[name] or Config.Cameras.full
  goal.dist, goal.height, goal.pitch, goal.yaw, goal.tx = pr.dist, pr.height, pr.pitch, 0.0, share(tx, 0.0, 1.0) or 0.5
end

local function startFromView()
  local p = me()
  local c, r, pc = GetFinalRenderedCamCoord(), GetFinalRenderedCamRot(2), GetEntityCoords(p)
  local rx, rz = math.rad(r.x), math.rad(r.z)
  local fx, fy, fz = -math.sin(rz) * math.cos(rx), math.cos(rz) * math.cos(rx), math.sin(rx)
  local flatDir = fx * fx + fy * fy
  local t = flatDir > 0.0001 and ((pc.x - c.x) * fx + (pc.y - c.y) * fy) / flatDir or 0.0
  local height = math.max(-1.0, math.min(1.0, c.z + fz * t - pc.z))
  at.tx = 0.5
  local vx, vy, vz = c.x - pc.x, c.y - pc.y, c.z - (pc.z + height)
  local flat = math.sqrt(vx * vx + vy * vy)
  at.height = height
  at.dist = math.max(0.5, math.sqrt(flat * flat + vz * vz))
  at.pitch = math.deg(math.atan(vz, flat))
  at.yaw = (math.deg(math.atan(-vx, vy)) - GetEntityHeading(p) + 540.0) % 360.0 - 180.0
end

function Camera.target(ped) who = ped end

function Camera.on(fromView, ped)
  if cam then return end
  who = ped
  snap()
  aspect, written = GetAspectRatio(false), {}
  cam = CreateCam('DEFAULT_SCRIPTED_CAMERA', true)
  Camera.preset('full')
  free, test, inWay = math.huge, nil, {}
  if fromView then
    startFromView()
  else
    for k, v in pairs(goal) do at[k] = v end
    faceClearSide()
  end
  show = math.min(at.dist, free)
  place()
  SetCamActive(cam, true)
  RenderScriptCams(true, not fromView, BLEND, true, true)
  CreateThread(function()
    local nextCare = 0
    while cam do
      snap()
      local now = GetGameTimer()
      if now >= nextCare then
        nextCare = now + CARE
        care()
      end
      for _, p in ipairs(inWay) do SetEntityLocallyInvisible(p) end
      for k, v in pairs(goal) do
        local d = v - at[k]
        at[k] = math.abs(d) < SETTLED and v or at[k] + d * EASE
      end
      look()
      place()
      Wait(0)
    end
  end)
end

function Camera.off(keepRendering)
  if not cam then return end
  if not keepRendering then RenderScriptCams(false, true, BLEND, true, true) end
  DestroyCam(cam, false)
  cam, who = nil, nil
end

function Camera.move(d)
  if type(d.preset) == 'string' then Camera.preset(d.preset, d.tx) end
  if type(d.stand) == 'table' then Camera.stand(d.stand) end
  local dx, dy, zoom, turn = tonumber(d.dx), tonumber(d.dy), tonumber(d.zoom), tonumber(d.turn)
  if dx then goal.yaw = goal.yaw - dx * 0.35 end
  if turn then goal.yaw = goal.yaw - turn end
  local rounds = math.floor((goal.yaw + 180.0) / 360.0) * 360.0
  goal.yaw, at.yaw = goal.yaw - rounds, at.yaw - rounds
  if dy then goal.pitch = math.max(-40.0, math.min(60.0, goal.pitch + dy * 0.25)) end
  if zoom then goal.dist = math.max(0.5, math.min(4.0, goal.dist + zoom)) end
end
