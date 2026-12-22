local RES = GetCurrentResourceName()
local SERVER, VERSION = 65535, 1

local function canOpen() return not Menu.taken() and not Screen.isOpen() and Menu.ready end

local OPEN = {
  store = function() return canOpen() and Menu.open('store') end,
  room = function() return canOpen() and Rooms.open() end,
  screen = Screen.open,
}

RegisterNetEvent(RES .. ':open', function(what)
  if source == SERVER and OPEN[what] then Bridge.onReady(OPEN[what]) end
end)

exports('apiVersion', function() return VERSION end)

exports('getOption', Pieces.option)

exports('isOpen', function() return Menu.mode or (Screen.isOpen() and 'screen') or (Menu.taken() and 'creator') or nil end)

exports('openStore', function()
  if not canOpen() then return false, 'not_now' end
  if Bridge.ui.call('ask', 'store') ~= true then return false, 'far' end
  return OPEN.store() == true
end)

exports('openRoom', function()
  if not canOpen() then return false, 'not_now' end
  return Rooms.open() == true
end)

exports('openScreen', function()
  Screen.open()
  return Screen.isOpen()
end)

exports('openInventory', function() return Bridge.ui.call('ask', 'inventory') end)

exports('wear', function(slot) return Dress.wear(slot) end)

exports('takeOff', function(key) return Bridge.ui.call('takeOff', key) end)

exports('getPiece', function(ref)
  local x = Pieces.ref(ref)
  if not x then return nil end
  local out = Pieces.about(x.g, x.cat, x.coll, x.li, x.tex or 0)
  local p = PlayerPedId()
  if Ped.gender(p) == x.g then out.colourCount = Menu.colours(p, x.cat, Ped.realColl(p, x.coll), x.li) end
  return out
end)

exports('getPieces', function(g, cat, ped)
  local p = ped == nil and PlayerPedId() or ped
  if math.type(p) ~= 'integer' or not Pieces.CAT[cat] or Ped.gender(p) ~= g then return nil end
  return Menu.pieces(p, g, cat)
end)

exports('admin', function(name, ...) return Bridge.ui.call('admin', name, ...) end)
