local RES = GetCurrentResourceName()
local FEMALE = joaat('mp_f_freemode_01')
local AWAY_MS = 10 * 60 * 1000
local LOAD_TRIES = 60

Worn = {}

local state = {}
local awaySince = {}
local numbers = {}

function Worn.genderOf(src)
  return GetEntityModel(GetPlayerPed(src)) == FEMALE and 'f' or 'm'
end

local function current(src)
  local s = state[src]
  return s and Bridge.framework.isCurrent(src, s.charId) and s or nil
end

local function shown(piece)
  return { piece.coll, piece.li, piece.tex, piece.shirt, piece.shirtTex, img = piece.image, label = piece.label, desc = piece.description }
end

local function wornFor(src)
  local s, out, g = current(src), {}, Worn.genderOf(src)
  for key, piece in pairs(s and s.slots or {}) do
    if piece.g == g then out[key] = shown(piece) end
  end
  return out
end

function Worn.push(src)
  if current(src) then TriggerClientEvent(RES .. ':worn', src, wornFor(src)) end
end

function Worn.slots(src)
  local s = current(src)
  return s and s.slots or nil
end

local function watchAway(uid)
  local mark = {}
  awaySince[uid] = mark
  SetTimeout(AWAY_MS, function()
    if awaySince[uid] ~= mark then return end
    awaySince[uid] = nil
    DB.wornAwayDeleteOne(uid)
  end)
end

local function park(charId, piece)
  awaySince[piece.uid] = nil
  if DB.run(DB.parkIn(piece.uid, charId, piece)) then return true end
  print(('^1[%s] clothing %s of character %s could not be saved^0'):format(RES, json.encode(piece), charId))
  return false
end
Worn.park = park

local function giveBack(src, s, piece, slot)
  if current(src) == s and Bridge.inventory.add(src, piece, slot) then return end
  park(s.charId, piece)
end

local function takeOff(src, s, key, wish)
  local piece = s.slots[key]
  if not piece then return true end
  local row = DB.wornRow(piece.uid)
  if current(src) ~= s or s.slots[key] ~= piece then return false, 'failed' end
  if not row or row.char ~= s.charId or row.slot ~= key then
    print(('^3[%s] character %s no longer owns the worn clothing %s; it was taken off^0'):format(RES, s.charId, piece.uid))
    s.slots[key] = nil
    return true
  end
  if not Bridge.inventory.canCarry(src, { piece }) then return false, 'full' end
  if not Guard.before('takeOff', src, piece) then return false, 'cancelled' end
  if not Bridge.inventory.commit(src, { DB.q.wornAway(piece.uid, s.charId) }) then return false, 'full' end
  if s.slots[key] == piece then s.slots[key] = nil end
  if current(src) == s and Bridge.inventory.add(src, piece, wish) then
    watchAway(piece.uid)
    Guard.after('takeOff', src, piece)
    return true
  end
  if current(src) == s and Bridge.inventory.commit(src, DB.retake(piece.uid, s.charId, key, piece)) then
    s.slots[key] = piece
    return false, 'full'
  end
  park(s.charId, piece)
  return false, 'full'
end

local function clear(src, s, key)
  local clash = Pieces.CLASH[key]
  local ok, why = takeOff(src, s, key)
  if not ok or not clash then return ok, why end
  return takeOff(src, s, clash)
end

local function refuse(src, why, full) Bridge.ui.notify(src, 'error', why == 'cancelled' and 'not_allowed' or full) end

local function putOn(src, s, piece)
  if not Bridge.inventory.commit(src, DB.retake(piece.uid, s.charId, piece.slot, piece)) then
    local row = DB.wornRow(piece.uid)
    return false, row and row.slot and 'copy' or 'failed'
  end
  awaySince[piece.uid] = nil
  if state[src] == s then s.slots[piece.slot] = piece end
  Guard.after('wear', src, piece)
  return true
end

local function wear(src, slot)
  local s = current(src)
  local piece = s and Bridge.inventory.get(src, slot)
  if not piece or type(piece.uid) ~= 'string' or not Pieces.SLOT[piece.slot] then return false, 'failed' end
  if piece.g ~= Worn.genderOf(src) then
    Bridge.ui.notify(src, 'error', 'wear_other_model')
    return false, 'model'
  end
  if not Guard.before('wear', src, piece) then
    refuse(src, 'cancelled')
    return false, 'cancelled'
  end
  local taken = Bridge.inventory.take(src, slot, piece.uid)
  if not taken then return false, 'failed' end
  taken = Pieces.now(taken)
  if current(src) ~= s then
    park(s.charId, taken)
    return false, 'failed'
  end
  local free, block = clear(src, s, taken.slot)
  if not free then
    giveBack(src, s, taken, slot)
    if current(src) == s then refuse(src, block, 'no_room_takeoff') end
    Worn.push(src)
    return false, block
  end
  if current(src) ~= s then
    park(s.charId, taken)
    return false, 'failed'
  end
  local ok, why = putOn(src, s, taken)
  if ok then
    Worn.push(src)
    return true
  end
  if why == 'copy' then
    print(('^3[%s] character %s tried to wear a copy of clothing %s; the copy was removed^0'):format(RES, s.charId, taken.uid))
    Bridge.ui.notify(src, 'error', 'wear_copy')
  else
    giveBack(src, s, taken, slot)
  end
  Worn.push(src)
  return false, why
end

function Worn.wear(src, slot)
  local ok, done, why = Guard.lock(src, function() return wear(src, slot) end)
  if not ok then return false, done end
  return done, why
end

local function pocket(src, piece) return Bridge.inventory.canCarry(src, { piece }) and Bridge.inventory.add(src, piece) end

function Worn.wearNew(src, piece)
  local s = current(src)
  if not s then return false end
  local fits = piece.g == Worn.genderOf(src) and Pieces.SLOT[piece.slot] and Guard.before('wear', src, piece) and clear(src, s, piece.slot)
  if fits and current(src) == s and putOn(src, s, piece) then return true end
  return current(src) == s and pocket(src, piece)
end

function Worn.give(src, piece, wear)
  local done
  if wear then done = Worn.wearNew(src, piece) else done = pocket(src, piece) end
  if wear then Worn.push(src) end
  if not done then return false, 'full' end
  return piece.uid
end

function Worn.remove(src, uid)
  local s = current(src)
  if not s then return false, 'player' end
  for key, piece in pairs(s.slots) do
    if piece.uid == uid then
      if not Bridge.inventory.commit(src, { DB.q.wornDrop(uid) }) then return false, 'failed' end
      if s.slots[key] == piece then s.slots[key] = nil end
      return piece
    end
  end
  for _, x in ipairs(Bridge.inventory.list(src) or {}) do
    if x.piece.uid == uid then
      local taken = Bridge.inventory.take(src, x.slot, uid)
      if not taken then return false, 'failed' end
      return taken
    end
  end
  return false, 'piece'
end

function Worn.takeOff(src, key, wish)
  local s = current(src)
  if not s or not Pieces.SLOT[key] then return false, 'failed' end
  local ok, done, why = Guard.lock(src, function() return takeOff(src, s, key, wish) end)
  if not ok then return false, done end
  if not done and current(src) == s then refuse(src, why, 'no_room_takeoff') end
  Worn.push(src)
  return done, why
end

function Worn.strip(src)
  local s = current(src)
  if not s then return false, 'failed' end
  local ok, done, why = Guard.lock(src, function()
    local blocked = false
    for _, def in ipairs(Config.WornSlots) do
      local off, block = takeOff(src, s, def.key)
      if not off and block ~= 'cancelled' then return false, block end
      blocked = blocked or not off
    end
    return not blocked, blocked and 'cancelled' or nil
  end)
  if not ok then return false, done end
  if not done and current(src) == s then refuse(src, why, 'no_room_take_all') end
  Worn.push(src)
  return done, why
end

local function bringBack(src, s, row)
  local piece = row.piece
  local clash = Pieces.CLASH[piece.slot]
  if not s.slots[piece.slot] and not (clash and s.slots[clash]) and DB.run(DB.retake(row.uid, s.charId, piece.slot, piece)) then
    s.slots[piece.slot] = piece
  elseif Bridge.inventory.canCarry(src, { piece }) and DB.run({ DB.q.wornDrop(row.uid) }) then
    if current(src) ~= s or not Bridge.inventory.add(src, piece) then park(s.charId, piece) end
  end
end

function Worn.settle(src)
  local s = current(src)
  if not s or #s.loose == 0 then return end
  local list
  for _ = 1, LOAD_TRIES do
    list = Bridge.inventory.list(src)
    if list then break end
    Wait(500)
    if current(src) ~= s then return end
  end
  if not list then return end
  local has = {}
  for _, x in ipairs(list) do has[x.piece.uid] = true end
  for _, row in ipairs(s.loose) do
    if has[row.uid] then DB.run({ DB.q.wornDrop(row.uid) }) else bringBack(src, s, row) end
    if current(src) ~= s then return end
  end
  s.loose = {}
end

function Worn.load(src)
  local charId = Bridge.framework.getCharId(src)
  if not charId or Bridge.closed then return end
  local s = { charId = charId, slots = {}, loose = {} }
  for _, row in ipairs(DB.worn(charId)) do
    if row.slot and Pieces.SLOT[row.slot] then
      s.slots[row.slot] = row.piece
    elseif not row.slot then
      awaySince[row.uid] = nil
      s.loose[#s.loose + 1] = row
    end
  end
  if not Bridge.framework.isCurrent(src, charId) then return end
  state[src] = s
  Worn.push(src)
  Guard.lock(src, function() Worn.settle(src) end)
  Worn.push(src)
end

local function slotArg(v)
  if type(v) == 'string' then return #v <= 24 and v:match('^%l+:%d+$') and v or nil end
  return Pieces.whole(v, 1, 1000)
end

local function numberOf(src, uid)
  local mine = numbers[src] or { last = 0, of = {} }
  numbers[src] = mine
  if not mine.of[uid] then
    mine.last = mine.last + 1
    mine.of[uid] = mine.last
  end
  return mine.of[uid]
end

local function wornList(src)
  local s, out = current(src), wornFor(src)
  for key, x in pairs(out) do x.id = numberOf(src, s.slots[key].uid) end
  return out
end

local function listFor(src)
  local out = {}
  for _, x in ipairs(Bridge.inventory.list(src) or {}) do
    local p = Pieces.now(x.piece)
    out[#out + 1] = { id = numberOf(src, p.uid), slot = x.slot, key = p.slot, label = p.label, desc = p.description, img = p.image, other = p.g ~= Worn.genderOf(src) or nil }
  end
  return out
end

function Worn.wardrobe(src) return { worn = wornList(src), list = listFor(src) } end

AddEventHandler('onResourceStop', function(name)
  if name ~= RES or Bridge.closed then return end
  local uids = {}
  for uid in pairs(awaySince) do uids[#uids + 1] = uid end
  if #uids > 0 then DB.wornAwayDeleteMany(uids) end
end)

Bridge.onReady(function()
  for _, g in ipairs({ 'm', 'f' }) do Pieces.aliases(g) end
  Bridge.framework.onLoaded(function(src) Worn.load(src) end)

  Bridge.framework.onUnloaded(function(src, charId)
    local s = state[src]
    state[src], numbers[src] = nil, nil
    Guard.drop(src)
    if not Bridge.closed then DB.wornAwayDelete(charId or s and s.charId) end
  end)

  Bridge.inventory.onUse(function(src, slot)
    if Bridge.framework.isDown(src) then return false end
    return Worn.wear(src, slot)
  end)

  Bridge.ui.register('worn', { rate = 1000, dead = true }, function(src)
    Worn.push(src)
    return true
  end)

  Bridge.ui.register('wear', { rate = 200 }, function(src, slot)
    slot = slotArg(slot)
    if not slot then return false, 'failed' end
    return Worn.wear(src, slot)
  end)

  Bridge.ui.register('takeOff', { rate = 200 }, function(src, key, wish)
    if type(key) ~= 'string' or not Pieces.SLOT[key] then return false, 'failed' end
    return Worn.takeOff(src, key, slotArg(wish))
  end)

  Bridge.ui.register('strip', { rate = 1000 }, function(src) return Worn.strip(src) end)

  Bridge.ui.register('wardrobe', { rate = 200 }, Worn.wardrobe)
end)

exports('pushWorn', Worn.push)
exports('wornOf', Worn.slots)
exports('slotOf', function(key) return Pieces.SLOT[key] and Pieces.SLOT[key].index or nil end)
