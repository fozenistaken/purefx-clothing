local RES = GetCurrentResourceName()
local CHECK, MOVED = 250, 0.0005
local ZONE = { face = 'head', torso = 'body', hands = 'hands', legs = 'legs', feet = 'feet' }
local VIEW = { mirror = { yaw = 26.0, tx = 0.7 }, tags = { yaw = 22.0, tx = 0.5 } }
local PART = { head = 0.68, body = 0.32, hands = -0.04, legs = -0.45, feet = -0.9 }

Screen = {}

local open, sent, health = false, nil, 0

function Screen.slots()
  local out = {}
  for i, s in ipairs(Config.WornSlots) do
    local cat = Pieces.CAT[s.cats[1]]
    out[i] = { key = s.key, label = s.label, icon = s.cats[1], zone = ZONE[cat and cat.cam] or 'body' }
  end
  return out
end

function Screen.unfit()
  local p = PlayerPedId()
  return Bridge.framework.isBusy() or IsPedInAnyVehicle(p, true) or IsEntityDead(p) or IsPedRagdoll(p) or IsPedFalling(p) or IsPedSwimming(p) or IsPedClimbing(p)
end

local function changed(a, b)
  if not b or math.abs(a.metre - b.metre) > MOVED then return true end
  for zone in pairs(PART) do
    local p, q = a.at[zone], b.at[zone]
    if (p == nil) ~= (q == nil) then return true end
    if p and (math.abs(p[1] - q[1]) > MOVED or math.abs(p[2] - q[2]) > MOVED) then return true end
  end
  return false
end

local function tellParts()
  local at = {}
  for zone, up in pairs(PART) do at[zone] = Camera.point(0.0, up) end
  local top, low = Camera.point(0.0, 0.5), Camera.point(0.0, -0.5)
  local m = { action = 'screenAt', at = at, metre = top and low and low[2] - top[2] or 0.3 }
  if not changed(m, sent) then return end
  sent = m
  SendNUIMessage(m)
end

function Screen.isOpen() return open end

function Screen.close()
  if not open then return end
  open = false
  SetNuiFocus(false, false)
  Bridge.ui.screen(false)
  SendNUIMessage({ action = 'screenClose' })
  Camera.off()
  FreezeEntityPosition(PlayerPedId(), false)
end

local function watch()
  local nextCheck = 0
  while open do
    tellParts()
    if GetGameTimer() >= nextCheck then
      nextCheck = GetGameTimer() + CHECK
      local now = GetEntityHealth(PlayerPedId())
      if now < health or Screen.unfit() then return Screen.close() end
      health = now
    end
    Wait(0)
  end
end

function Screen.open()
  if open or Menu.isOpen() or not Menu.ready or not Bridge.framework.isLoaded() then return end
  if not Ped.gender(PlayerPedId()) then
    Bridge.ui.notify('error', 'only_freemode')
    return
  end
  if Screen.unfit() then
    Bridge.ui.notify('error', 'not_now')
    return
  end
  local data = Bridge.ui.call('wardrobe')
  if type(data) ~= 'table' or open or Menu.isOpen() or Screen.unfit() then return end
  local p, view = PlayerPedId(), Pieces.option('clothing')
  if TryOn then TryOn.stop() end
  open, sent, health = true, nil, GetEntityHealth(p)
  SetNuiFocus(true, true)
  Bridge.ui.screen(true)
  FreezeEntityPosition(p, true)
  ClearPedTasks(p)
  Camera.on()
  Camera.frame(VIEW[view], true)
  SendNUIMessage({ action = 'screen', view = view, hair = Hair.on, slots = Screen.slots(), data = data, texts = Texts, lang = Config.Locale })
  CreateThread(watch)
end

local function answer(fn)
  return function(d, cb)
    if not open or type(d) ~= 'table' then cb({ ok = false }) return end
    local ok = fn(d)
    local data = Bridge.ui.call('wardrobe')
    cb({ ok = ok == true, data = type(data) == 'table' and data or nil })
  end
end

RegisterNUICallback('screenWear', answer(function(d) return Dress.wear(d.slot) end))
RegisterNUICallback('screenTakeOff', answer(function(d) return Bridge.ui.call('takeOff', d.key) end))
RegisterNUICallback('screenStrip', answer(function() return Bridge.ui.call('strip') end))
RegisterNUICallback('screenCam', function(d, cb)
  if open and type(d) == 'table' then Camera.move({ dy = d.dy, zoom = d.zoom }) end
  cb({})
end)
RegisterNUICallback('screenOutfits', function(d, cb)
  if not open or type(d) ~= 'table' then cb({}) return end
  local p, res, why, extra = PlayerPedId()
  if d.act == 'save' then res, why, extra = Bridge.ui.call('outfits', 'save', d.name, Ped.components(p), Ped.props(p), d.overwrite == true)
  elseif d.act == 'import' then res, why, extra = Bridge.ui.call('outfits', 'import', d.code)
  else res, why, extra = Bridge.ui.call('outfits', d.act, d.id) end
  local out = { ok = res ~= false, why = res == false and (why or 'failed') or nil, extra = extra }
  if type(res) == 'table' then out.missing, out.code, out.outfits = res.missing, res.code, res.outfits end
  if d.act == 'wear' then out.wardrobe = Bridge.ui.call('wardrobe') end
  cb(out)
end)

function Screen.outfits()
  if not open then Screen.open() end
  if open then SendNUIMessage({ action = 'screenOutfits' }) end
end

RegisterNUICallback('screenClose', function(_, cb)
  Screen.close()
  cb({})
end)

RegisterCommand(Config.Screen.command, function()
  if open then Screen.close() else Screen.open() end
end, false)
RegisterKeyMapping(Config.Screen.command, L('screen_help'), 'keyboard', Config.Screen.key)
RegisterCommand(Config.PersonalOutfits.command, function() Screen.outfits() end, false)

AddEventHandler(RES .. ':used', function()
  if Config.Screen.onUse then CreateThread(Screen.open) end
end)

Bridge.onReady(function() Bridge.framework.onUnloaded(Screen.close) end)

AddEventHandler('onResourceStop', function(r)
  if r == RES then Screen.close() end
end)
