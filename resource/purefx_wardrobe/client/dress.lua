local RES = GetCurrentResourceName()
local SERVER = 65535
local CHECKS = { 1000, 2000, 3000 }
local SETTLE = 250

Dress = {}

local worn, uniform, held, checking = nil, nil, false, 0

local function put(w)
  local p = PlayerPedId()
  local g = Ped.gender(p)
  if not g then return end
  local off = Config.Off[g] or {}
  for _, s in ipairs(Config.WornSlots) do
    local v = w[s.key]
    if s.prop then
      if v then Ped.setPiece(p, s, Ped.realColl(p, v[1]), v[2], v[3]) else ClearPedProp(p, s.prop) end
    elseif v then
      Ped.setPiece(p, s, Ped.realColl(p, v[1]), v[2], v[3])
    elseif off[s.comp] and not (s.comp == 10 and (w.gloves or w.decal)) then
      Ped.setComp(p, s.comp, '', off[s.comp], 0)
    end
  end
  local st = Match.state
  st.glove = w.gloves and { Ped.realColl(p, w.gloves[1]), w.gloves[2], w.gloves[3] } or nil
  st.shirt = w.top and w.top[4] or 'auto'
  st.shirtTex = w.top and w.top[5] or 0
  st.arm = 'auto'
  Ped.setComp(p, 8, '', Config.NoUndershirt[g], 0)
  Match.auto(p)
end

local function isOn(w)
  local p = PlayerPedId()
  for _, s in ipairs(Config.WornSlots) do
    local v = w[s.key]
    local coll, li
    if s.prop then coll, li = Ped.getProp(p, s.prop) else coll, li = Ped.getComp(p, s.comp) end
    if v and (li ~= v[2] or coll:lower() ~= v[1]:lower()) then return false end
    if not v and s.prop and li >= 0 then return false end
  end
  return true
end

function Dress.apply(w)
  local was = not uniform and not held and worn or nil
  worn, uniform = w, nil
  Motion.run(was, w, function()
    if worn == w and not uniform then put(w) end
  end)
  TriggerEvent(RES .. ':wornChanged', w)
end

local function putUniform()
  Ped.putLook(uniform)
  Match.uniform(PlayerPedId(), uniform)
end

function Dress.again()
  if held then return end
  if uniform then
    putUniform()
  elseif worn then
    put(worn)
  end
end

local WARDROBE_GAP = 250
local lastStart, gotAt, got, asking = -WARDROBE_GAP, -1, nil, false

function Dress.wardrobe()
  local need = GetGameTimer()
  while asking or gotAt < need do
    if not asking then
      asking = true
      local gap = lastStart + WARDROBE_GAP - GetGameTimer()
      if gap > 0 then Wait(gap) end
      local start = GetGameTimer()
      lastStart = start
      got, gotAt, asking = Bridge.ui.call('wardrobe'), start, false
    else
      Wait(0)
    end
  end
  return got
end

function Dress.worn() return worn end

function Dress.uniform(look)
  uniform = look
  putUniform()
end

function Dress.civil()
  uniform = nil
  if worn then put(worn) end
end

function Dress.hold(on) held = on end

local function soon()
  SetTimeout(SETTLE, Dress.again)
end

local function checkAfterLogin()
  checking = checking + 1
  local mine = checking
  CreateThread(function()
    for _, ms in ipairs(CHECKS) do
      Wait(ms)
      if checking ~= mine then return end
      if worn and not uniform and not held and Ped.gender(PlayerPedId()) and not isOn(worn) then put(worn) end
    end
  end)
end

function Dress.wear(slot)
  if Bridge.framework.isBusy() then
    Bridge.ui.notify('error', 'not_now')
    return false
  end
  return Bridge.ui.call('wear', slot)
end

RegisterNetEvent(RES .. ':worn', function(w)
  if source ~= SERVER or type(w) ~= 'table' then return end
  Bridge.onReady(function() Dress.apply(w) end)
end)

Bridge.onReady(function()
  local function ask()
    uniform = nil
    Bridge.ui.call('worn')
    checkAfterLogin()
  end
  Bridge.framework.onLoaded(ask)
  Bridge.framework.onUnloaded(function() worn, uniform, checking = nil, nil, checking + 1 end)
  Bridge.ui.onPedChanged(soon)
  Bridge.creator.onApplied(soon)
  if Bridge.framework.isLoaded() then CreateThread(ask) end
end)

exports('useClothing', function(_, slot)
  local n = type(slot) == 'table' and Pieces.whole(slot.slot, 1, 1000)
  if not n then return end
  CreateThread(function()
    Dress.wear(n)
    TriggerEvent(RES .. ':used')
  end)
end)
exports('redress', Dress.again)
exports('worn', Dress.worn)
exports('slots', function() return Config.WornSlots end)
