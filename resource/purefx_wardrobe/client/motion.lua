local LOAD = 1000

Motion = {}

local function allowed()
  local p = PlayerPedId()
  return not (Bridge.framework.isBusy() or IsPedInAnyVehicle(p, true) or IsEntityDead(p) or IsPedRagdoll(p) or IsPedFalling(p)
    or IsPedSwimming(p) or IsPedClimbing(p))
end

local function differs(a, b)
  if not a or not b then return a ~= b end
  for i = 1, 5 do
    if a[i] ~= b[i] then return true end
  end
  return false
end

local function motionFor(was, now)
  local pick
  for _, s in ipairs(Config.WornSlots) do
    local m = Config.Motions[s.key]
    if m and differs(was[s.key], now[s.key]) and (not pick or s.key == 'top') then
      pick = now[s.key] and m.on or m.off or m.on
    end
  end
  return pick
end

local function load(dict)
  if not DoesAnimDictExist(dict) then return false end
  RequestAnimDict(dict)
  local stop = GetGameTimer() + LOAD
  while not HasAnimDictLoaded(dict) do
    if GetGameTimer() > stop then return false end
    Wait(0)
  end
  return true
end

function Motion.run(was, now, change)
  local m = Config.Motions and was and allowed() and motionFor(was, now)
  if not m then return change() end
  CreateThread(function()
    if load(m.dict) then
      TaskPlayAnim(PlayerPedId(), m.dict, m.clip, 4.0, 4.0, m.time, m.walk and 48 or 0, 0.0, false, false, false)
      RemoveAnimDict(m.dict)
      Wait(m.at)
    end
    change()
  end)
end
