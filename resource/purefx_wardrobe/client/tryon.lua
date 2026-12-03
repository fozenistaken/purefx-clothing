local RES = GetCurrentResourceName()
local MAX_PIECES = 20
local ARMS = { tops = true, gloves = true, decals = true, gear = true }

TryOn = {}

local own, tried, owner
local filming = false

local function free()
  return Bridge.framework ~= nil and Bridge.framework.isLoaded() and not Menu.isOpen() and not Screen.isOpen() and not Pack.isShown()
end

local function put(p, x)
  local def = Pieces.CAT[x.cat]
  local coll = Ped.realColl(p, x.coll)
  Ped.setPiece(p, def, coll, x.li, x.tex)
  return coll
end

local function dress(p, list, state)
  local match = false
  for _, x in ipairs(list) do
    local coll = put(p, x)
    if x.cat == 'tops' then state.shirt, state.shirtTex, state.arm = x.shirt or 'auto', x.shirtTex == 1 and 1 or 0, 'auto' end
    if x.cat == 'gloves' then state.glove = { coll, x.li, x.tex or 0 } elseif x.cat == 'decals' then state.glove = nil end
    match = match or ARMS[x.cat] == true
  end
  if match then Match.with(state, function() Match.auto(p) end) end
end

local function bare(g)
  local out = { ['3'] = { '', Config.BareArms[g], 0 }, ['8'] = { '', Config.NoUndershirt[g], 0 } }
  for comp, li in pairs(Config.Off[g]) do out[tostring(comp)] = { '', li, 0 } end
  for _, a in ipairs(Ped.PROPS) do out['p' .. a] = { '', -1, 0 } end
  return out
end

local function wearOwn()
  local p = PlayerPedId()
  Ped.putLook(own, p)
  dress(p, tried, Match.copy())
end

local function stopOwn()
  if not own then return end
  local look = own
  own, tried = nil, nil
  Dress.hold(false)
  Ped.putLook(look, PlayerPedId())
end

local function film(on, ped)
  if on and not filming then
    filming = true
    FreezeEntityPosition(PlayerPedId(), true)
    ClearPedTasks(PlayerPedId())
    Camera.on(false, ped)
  elseif not on and filming then
    filming = false
    Camera.off()
    FreezeEntityPosition(PlayerPedId(), false)
  end
end

function TryOn.stop()
  stopOwn()
  film(false)
  owner = nil
end

local function read(list)
  if type(list) ~= 'table' then return nil end
  if #list == 0 then list = { list } end
  if #list > MAX_PIECES then return nil end
  local out, g = {}, nil
  for i, ref in ipairs(list) do
    local x = Pieces.ref(ref)
    if not x or (g and x.g ~= g) then return nil end
    out[i], g = x, x.g
  end
  return out, g
end

local function localPed(ped)
  return math.type(ped) == 'integer' and DoesEntityExist(ped) and not IsPedAPlayer(ped) and not NetworkGetEntityIsNetworked(ped) and Ped.gender(ped) ~= nil
end

local function onOther(ped, list, g)
  if not localPed(ped) then return false, 'ped' end
  local model = Ped.gender(ped)
  if g and g ~= model then return false, 'model' end
  Ped.putLook(bare(model), ped)
  if list then dress(ped, list, { shirt = 'auto', shirtTex = 0, arm = 'auto' }) end
  return true
end

exports('tryOn', function(piece, ped)
  local list, g
  if piece ~= nil then
    list, g = read(piece)
    if not list then return false, 'piece' end
  end
  if ped ~= nil then return onOther(ped, list, g) end
  if not list then
    stopOwn()
    return true
  end
  if not free() then return false, 'not_now' end
  if g ~= Ped.gender(PlayerPedId()) then return false, 'model' end
  owner = GetInvokingResource() or RES
  if not own then
    own = Ped.look()
    Dress.hold(true)
  end
  tried = list
  wearOwn()
  return true
end)

exports('tryOnCamera', function(d)
  if d == nil then
    film(false)
    return true
  end
  if type(d) ~= 'table' then return false, 'value' end
  if d.ped ~= nil and not localPed(d.ped) then return false, 'ped' end
  if d.category ~= nil and not Pieces.CAT[d.category] then return false, 'category' end
  if not filming and not free() then return false, 'not_now' end
  owner = GetInvokingResource() or RES
  film(true, d.ped)
  Camera.target(d.ped)
  Camera.move({ preset = d.category and Pieces.CAT[d.category].cam or nil, tx = d.tx, stand = d.stand, turn = d.turn, zoom = d.zoom, dx = d.dx, dy = d.dy })
  return true
end)

AddEventHandler(RES .. ':wornChanged', function()
  if not own then return end
  own = Ped.look()
  dress(PlayerPedId(), tried, Match.copy())
end)

Bridge.onReady(function()
  Bridge.framework.onUnloaded(TryOn.stop)
  Bridge.ui.onPedChanged(function()
    if own then
      own, tried = nil, nil
      Dress.hold(false)
    end
    film(false)
  end)
end)

AddEventHandler('onResourceStop', function(r)
  if r == owner or r == RES then TryOn.stop() end
end)
