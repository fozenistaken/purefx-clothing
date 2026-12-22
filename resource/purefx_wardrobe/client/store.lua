local RES = GetCurrentResourceName()
local SERVER = 65535
local LOGIN_WAIT, QUIET_STEP, QUIET_STEPS = 1500, 250, 6
local CREATOR_WAIT, CREATOR_BLEND, RETRY = 4000, 400, 1000

local busy, keep = false, nil
local starting, hurry = false, false

local function canOpen()
  return not Menu.taken() and Menu.ready and not IsPedInAnyVehicle(PlayerPedId(), false)
end

local function requiredCategories()
  local out = {}
  for _, key in ipairs(Config.Starter.required) do 
    local cat = Pieces.SLOT[key].cats[1]
    if not Pieces.CAT[cat].off then out[#out + 1] = cat end
  end
  return out
end

local function settled()
  if Bridge.creator.settled then Bridge.creator.settled() end
end

local function screenTaken()
  return IsNuiFocused() or IsScreenFadedOut() or IsPlayerSwitchInProgress() or Bridge.creator.isOpen()
end

local function openStarter(fromCreator)
  hurry = hurry or fromCreator
  if starting or Menu.mode == 'starter' then return end
  starting = true
  while not Menu.ready do Wait(100) end
  local opened = false
  while not opened and Bridge.ui.call('starterNeeded') == true do
    local quiet = 0
    while not hurry and quiet < QUIET_STEPS do
      Wait(QUIET_STEP)
      quiet = screenTaken() and 0 or quiet + 1
    end
    if not Menu.taken() and Ped.gender(PlayerPedId()) then
      opened = Menu.open('starter', { fromView = hurry, required = requiredCategories(), keep = keep, back = Bridge.creator.canReopen() })
    end
    if not opened then Wait(RETRY) end
  end
  if hurry and not opened then settled() end
  starting, hurry = false, false
end

local function guarded(fn)
  if busy then return false, 'busy' end
  busy = true
  local res = table.pack(fn())
  busy = false
  return table.unpack(res, 1, res.n)
end

RegisterNUICallback('starter', function(d, cb)
  if Menu.mode ~= 'starter' or type(d.pieces) ~= 'table' then cb({ ok = false }) return end
  local ok, why = guarded(function() return Bridge.ui.call('starter', d.pieces) end)
  cb({ ok = ok == true, why = ok ~= true and why or nil })
  if ok == true or why == 'done' then
    keep = nil
    Menu.close()
    settled()
  end
end)

RegisterNUICallback('starterBack', function(d, cb)
  cb({})
  if Menu.mode ~= 'starter' or busy or not Bridge.creator.canReopen() then return end
  keep = type(d.pieces) == 'table' and d.pieces or nil
  Menu.hide(true)
  Bridge.creator.reopen()
  local deadline = GetGameTimer() + CREATOR_WAIT
  while not IsNuiFocused() and GetGameTimer() < deadline do Wait(50) end
  Wait(CREATOR_BLEND)
  if not Menu.taken() then Camera.off(IsNuiFocused()) end
end)

RegisterNUICallback('buy', function(d, cb)
  if (Menu.mode ~= 'store' and Menu.mode ~= 'gift') or type(d.basket) ~= 'table' then cb({ ok = false }) return end
  local ok, res = guarded(function() return Bridge.ui.call('buy', d.basket, d.pay, d.wearNow == true, Menu.mode == 'gift') end)
  cb({ ok = ok == true, total = ok == true and res or 0, why = ok ~= true and res or nil })
end)

RegisterNUICallback('setPrices', function(d, cb)
  if not Menu.mode or not Menu.admin or type(d.keys) ~= 'table' then cb({ ok = false }) return end
  cb({ ok = Bridge.ui.call('setPrices', d.keys, d.price) == true })
end)

RegisterNetEvent(RES .. ':adminOpen', function()
  if source == SERVER then Bridge.onReady(function() Menu.open('gift') end) end
end)

Bridge.onReady(function()
  local spots = {}
  local function marks()
    local blips = {}
    for _, s in ipairs(Live.stores()) do
      if s.blip ~= false then blips[#blips + 1] = { coords = s.coords, label = s.label or L('store'), look = s.blip or nil } end
    end
    Bridge.ui.blips(blips)
  end
  local function build()
    for _, spot in ipairs(spots) do spot.remove() end
    spots = {}
    for i, s in ipairs(Live.stores()) do
      local label = s.label or L('store')
      spots[i] = Bridge.ui.spot({ id = 'store' .. i, coords = s.coords, radius = s.radius, label = label, icon = 'shirt', canUse = canOpen, onUse = function() Menu.open('store') end })
    end
    marks()
  end
  build()
  Live.onChange('store', build)
  Live.onChange('setting', marks)
  Bridge.creator.onDone(function() openStarter(true) end)
  Bridge.framework.onLoaded(function()
    keep = nil
    Wait(LOGIN_WAIT)
    openStarter(false)
  end)
end)
