local RES = GetCurrentResourceName()
local SERVER = 65535
local HOME = 'purefxHome'
local SETTLE = 1500

Peds = {}

local list

function Peds.list()
  if not list then
    local ok, v = pcall(json.decode, LoadResourceFile(RES, 'lists/peds.json') or '[]')
    list = {}
    for _, n in ipairs(ok and type(v) == 'table' and v or {}) do
      if type(n) == 'string' then list[#list + 1] = n end
    end
  end
  return list
end

local byHash

function Peds.nameOf(hash)
  if not byHash then
    byHash = {}
    for _, n in ipairs(Peds.list()) do byHash[joaat(n)] = n end
  end
  return byHash[hash]
end

function Peds.known(model)
  if type(model) ~= 'string' then return false end
  for _, n in ipairs(Peds.list()) do
    if n == model then return true end
  end
  return false
end

function Peds.become(model, head)
  local p = PlayerPedId()
  if Ped.gender(p) then LocalPlayer.state:set(HOME, GetEntityModel(p), false) end
  if model then return Ped.setModel(model) end
  local home = LocalPlayer.state[HOME]
  if not home then return p end
  p = Ped.setModel(home)
  if GetEntityModel(p) ~= home then return p end
  if head then Ped.setHead(p, head) end
  Dress.again()
  return p
end

local function saved()
  local m = Bridge.ui.call('pedGet')
  return type(m) == 'string' and m or false
end

local function applySaved()
  local m = saved()
  if not m then return end
  Wait(SETTLE)
  Peds.become(m)
end

local function openMenu()
  local now, info = saved(), nil
  if not Ped.gender(PlayerPedId()) then
    if not LocalPlayer.state[HOME] then
      Bridge.ui.notify('error', 'only_freemode')
      return
    end
    info = Creator.info()
    Peds.become(false, Look.clean(info.head))
  end
  Creator.edit(true, nil, { peds = Peds.list(), ped = now }, info)
end

RegisterNetEvent(RES .. ':pedMenu', function()
  if source == SERVER then Bridge.onReady(openMenu) end
end)

Bridge.onReady(function()
  Bridge.framework.onLoaded(applySaved)
  if Bridge.framework.isLoaded() then CreateThread(applySaved) end
end)
