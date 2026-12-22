Starter = {}

local function hasClothes(src)
  if next(Worn.slots(src) or {}) then return true end
  local list = Bridge.inventory.list(src)
  if not list then return nil end
  return #list > 0
end

local function give(src, charId)
  local row = DB.starter(charId)
  if not row or row.given or not Worn.slots(src) then return end
  if not DB.starterGiven(charId) then return end
  for _, piece in ipairs(row.outfit) do Store.mint(piece) end
  local saved = Records.save(row.outfit)
  for _, piece in ipairs(row.outfit) do
    if not saved or not Worn.wearNew(src, piece, piece.g) then Worn.park(charId, piece) end
  end
  Worn.push(src)
end

local function needed(src, charId)
  if not Config.Starter.enabled or not charId or not Worn.slots(src) or DB.starter(charId) then return false end
  local clothes = hasClothes(src)
  if clothes == nil then return false end
  if clothes then
    DB.starterAdd(charId, {}, true)
    return false
  end
  return true
end

function Starter.needed(src) return needed(src, Bridge.framework.getCharId(src)) end

local function read(src, list)
  if type(list) ~= 'table' or #list == 0 or #list > #Config.WornSlots then return nil, 'basket' end
  local g, out, used = Worn.genderOf(src), {}, {}
  for i = 1, #list do
    local piece = Pieces.clean(g, list[i])
    if not piece or Pieces.now(piece) ~= piece or used[piece.slot] or Pieces.CAT[list[i].cat].off or not Pieces.forSale(piece) then return nil, 'basket' end
    used[piece.slot] = true
    out[i] = piece
  end
  if used.gloves and used.decal then return nil, 'basket' end
  for _, key in ipairs(Config.Starter.required) do
    if not used[key] and not Pieces.CAT[Pieces.SLOT[key].cats[1]].off then return nil, 'missing' end
  end
  return out
end

local function take(src, list)
  local charId = Bridge.framework.getCharId(src)
  if not needed(src, charId) then return false, 'done' end
  local outfit, why = read(src, list)
  if not outfit then return false, why end
  if not DB.starterAdd(charId, outfit, false) then return false, 'done' end
  if Bridge.framework.isCurrent(src, charId) then give(src, charId) end
  return true
end

Bridge.onReady(function()
  Bridge.ui.register('starterNeeded', { rate = 200, dead = true }, function(src)
    return Starter.needed(src)
  end)

  Bridge.ui.register('starter', { rate = 500, dead = true }, function(src, list)
    local ok, done, why = Guard.lock(src, function() return take(src, list) end)
    if not ok then return false, done end
    return done, why
  end)

  Bridge.framework.onLoaded(function(src, charId)
    Guard.lock(src, function() give(src, charId) end)
  end)
end)
