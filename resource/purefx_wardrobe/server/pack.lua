local RES = GetCurrentResourceName()
local PAGES = {
  ox_inventory = { 'web/build/index.html', 'connect-ox.js' },
  ['qb-inventory'] = { 'html/index.html', 'connect-qb.js' },
}

Names = {}

local known = {}

local function charOf(who)
  if math.type(who) == 'integer' then return Bridge.framework.getCharId(who) end
  return type(who) == 'string' and #who >= 1 and #who <= 64 and who or nil
end

function Names.set(owner, viewer, target, on)
  viewer, target = charOf(viewer), charOf(target)
  if not viewer or not target or viewer == target then return false, 'player' end
  local mine = known[owner] or {}
  known[owner] = mine
  mine[viewer] = mine[viewer] or {}
  mine[viewer][target] = on or nil
  if next(mine[viewer]) == nil then mine[viewer] = nil end
  return true
end

function Names.of(viewer, target)
  local a, b = Bridge.framework.getCharId(viewer), Bridge.framework.getCharId(target)
  local show = Config.GiveShows == 'name'
  for _, mine in pairs(known) do show = show or (mine[a] ~= nil and mine[a][b] == true) end
  return show and Bridge.framework.getName(target) or nil
end

AddEventHandler('onResourceStop', function(owner) known[owner] = nil end)

local function connected()
  local name = Bridge.names.inventory
  local page = PAGES[name]
  if not page then return end
  local line = ('<script src="https://cfx-nui-%s/html/inventory/%s"></script>'):format(RES, page[2])
  local html = LoadResourceFile(name, page[1]) or ''
  if html:find(line, 1, true) then return end
  print(('^3[%s] %s shows its own screen. For the PureFX screen, put this line before </head> in %s/%s (again after every update of %s): %s^0')
    :format(RES, name, name, page[1], name, line))
end

local function coordsOf(src)
  local ped = GetPlayerPed(src)
  return ped and ped ~= 0 and DoesEntityExist(ped) and GetEntityCoords(ped) or nil
end

local function people(src)
  local here, world = coordsOf(src), GetPlayerRoutingBucket(src)
  local found, out = {}, {}
  if not here then return out end
  for _, other in ipairs(Bridge.framework.players()) do
    local there = other ~= src and GetPlayerRoutingBucket(other) == world and coordsOf(other)
    local far = there and #(here - there)
    if far and far <= Config.GiveRange then found[#found + 1] = { id = other, far = far } end
  end
  table.sort(found, function(a, b) return a.far < b.far end)
  for i, x in ipairs(found) do out[i] = { id = x.id, name = Names.of(src, x.id) } end
  return out
end

Bridge.onReady(function()
  Bridge.ui.register('pack', { rate = 200, dead = true }, function(src)
    local out = Worn.wardrobe(src)
    out.name = Bridge.framework.getName(src)
    out.cash, out.bank = Bridge.framework.getMoney(src, 'cash'), Bridge.framework.getMoney(src, 'bank')
    return out
  end)

  Bridge.ui.register('people', { rate = 500 }, people)

  connected()
end)
