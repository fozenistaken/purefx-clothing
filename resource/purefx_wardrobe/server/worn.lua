local RES = GetCurrentResourceName()
local FEMALE = joaat('mp_f_freemode_01')
local AWAY_MS = 10 * 60 * 1000
local LOAD_TRIES = 60
local LOG_MS = 10000
local MAX_TEXT = 1000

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
  local out = Records.fresh(piece)
  if not Bridge.inventory.commit(src, { DB.q.wornAway(out.uid, s.charId), DB.q.madePut(out.uid, out.stamp, out) }) then return false, 'full' end
  if s.slots[key] == piece then s.slots[key] = nil end
  if current(src) == s and Bridge.inventory.add(src, out, wish) then
    watchAway(out.uid)
    Guard.after('takeOff', src, out)
    return true
  end
  if current(src) == s and Bridge.inventory.commit(src, DB.retake(out.uid, s.charId, key, out)) then
    s.slots[key] = out
    return false, 'full'
  end
  park(s.charId, out)
  return false, 'full'
end

local function clear(src, s, key)
  local clash = Pieces.CLASH[key]
  local ok, why = takeOff(src, s, key)
  if not ok or not clash then return ok, why end
  return takeOff(src, s, clash)
end

local function refuse(src, why, full) Bridge.ui.notify(src, 'error', why == 'cancelled' and 'not_allowed' or full) end

local function putOn(src, s, piece, queries)
  if not Bridge.inventory.commit(src, queries) then
    local row = DB.wornRow(piece.uid)
    return false, row and row.slot and 'copy' or 'failed'
  end
  awaySince[piece.uid] = nil
  if state[src] == s then s.slots[piece.slot] = piece end
  Guard.after('wear', src, piece)
  return true
end

local function dropCopy(src, s, uid)
  print(('^3[%s] character %s tried to wear a copy of clothing %s; the copy was removed^0'):format(RES, s.charId, uid))
  Bridge.ui.notify(src, 'error', 'wear_copy')
  return false, 'copy'
end

local function notReal(src, s, slot, item, why)
  if why == 'failed' then return false, 'failed' end
  local row = why == 'stale' and DB.wornRow(item.uid)
  if current(src) ~= s then return false, 'failed' end
  if row and row.slot and Bridge.inventory.take(src, slot, item.uid) then return dropCopy(src, s, item.uid) end
  if Guard.rate(src, 'fake', LOG_MS) then
    print(('^3[%s] character %s tried to wear a clothing item that is not on record (%s)^0'):format(RES, s.charId, item.uid:sub(1, 32):gsub('%c', '?')))
  end
  Bridge.ui.notify(src, 'error', 'wear_fake')
  return false, 'fake'
end

local function wear(src, slot)
  local s = current(src)
  local item = s and Bridge.inventory.get(src, slot)
  if not item or type(item.uid) ~= 'string' then return false, 'failed' end
  local piece, why = Records.real(item)
  if current(src) ~= s then return false, 'failed' end
  if not piece then return notReal(src, s, slot, item, why) end
  piece = Pieces.now(piece)
  if not Pieces.SLOT[piece.slot] then return false, 'failed' end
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
  if not Records.same(taken, item) then
    if current(src) == s then Bridge.inventory.add(src, taken, slot) end
    return false, 'failed'
  end
  if current(src) ~= s then
    park(s.charId, piece)
    return false, 'failed'
  end
  local free, block = clear(src, s, piece.slot)
  if not free then
    giveBack(src, s, piece, slot)
    if current(src) == s then refuse(src, block, 'no_room_takeoff') end
    Worn.push(src)
    return false, block
  end
  if current(src) ~= s then
    park(s.charId, piece)
    return false, 'failed'
  end
  local ok, no = putOn(src, s, piece, DB.wearFrom(piece.uid, piece.stamp, s.charId, piece.slot, piece))
  if ok then
    Worn.push(src)
    return true
  end
  if no == 'copy' then dropCopy(src, s, piece.uid) else giveBack(src, s, piece, slot) end
  Worn.push(src)
  return false, no
end

function Worn.wear(src, slot)
  local ok, done, why = Guard.lock(src, function() return wear(src, slot) end)
  if not ok then return false, done end
  return done, why
end

local function pocket(src, piece) return Bridge.inventory.canCarry(src, { piece }) and Bridge.inventory.add(src, piece) end

function Worn.wearNew(src, piece, g)
  local s = current(src)
  if not s then return false end
  local fits = piece.g == (g or Worn.genderOf(src)) and Pieces.SLOT[piece.slot] and Guard.before('wear', src, piece) and clear(src, s, piece.slot)
  if fits and current(src) == s and putOn(src, s, piece, DB.retake(piece.uid, s.charId, piece.slot, piece)) then return true end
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
      if not Bridge.inventory.commit(src, { DB.q.wornDrop(uid), DB.q.madeDrop(uid) }) then return false, 'failed' end
      if s.slots[key] == piece then s.slots[key] = nil end
      return piece
    end
  end
  local row = DB.made(uid)
  if current(src) ~= s then return false, 'player' end
  for _, x in ipairs(Bridge.inventory.list(src) or {}) do
    if x.piece.uid == uid and (not row or Records.same(row, x.piece)) then
      local taken = Bridge.inventory.take(src, x.slot, uid)
      if not taken then return false, 'failed' end
      DB.run({ DB.q.madeDrop(uid) })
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

local function samePiece(p, want) return p.coll:lower() == want[1]:lower() and p.li == want[2] and p.tex == want[3] end

local function free(src, def, want)
  local piece = Pieces.clean(Worn.genderOf(src), { cat = def.cats[1], coll = want[1], li = want[2], tex = want[3] })
  return piece and Records.save({ Store.mint(piece) }) and Worn.wearNew(src, piece)
end

function Worn.wearOutfit(src, wanted)
  local s = current(src)
  if not s then return false, 'failed' end
  local ok, missing = Guard.lock(src, function()
    local out = {}
    for _, def in ipairs(Config.WornSlots) do
      local want, cur = wanted[def.key], s.slots[def.key]
      if not want then
        if cur then takeOff(src, s, def.key) end
      elseif not (cur and samePiece(cur, want)) then
        local found
        for _, x in ipairs(Bridge.inventory.list(src) or {}) do
          if x.piece.slot == def.key and samePiece(x.piece, want) then found = x break end
        end
        local on = found and wear(src, found.slot) or (not found and Config.Items == false and free(src, def, want))
        if not on then out[#out + 1] = def.key end
      end
      if current(src) ~= s then return out end
    end
    return out
  end)
  Worn.push(src)
  if not ok then return false, missing end
  return missing
end

local function bringBack(src, s, row)
  local piece = row.piece
  local clash = Pieces.CLASH[piece.slot]
  if not s.slots[piece.slot] and not (clash and s.slots[clash]) and DB.run(DB.retake(row.uid, s.charId, piece.slot, piece)) then
    s.slots[piece.slot] = piece
    return true
  end
  if not Bridge.inventory.canCarry(src, { piece }) then return row.parked or park(s.charId, piece) end
  local out = Records.fresh(piece)
  if not DB.run({ DB.q.wornDrop(row.uid), DB.q.madePut(row.uid, out.stamp, out) }) then return false end
  if current(src) ~= s or not Bridge.inventory.add(src, out) then park(s.charId, out) end
  return true
end

local function settleRow(src, s, row, has)
  local real = has and DB.made(row.uid)
  if current(src) ~= s then return false end
  if has and (not real or Records.same(real, has.piece)) then return DB.run({ DB.q.wornDrop(row.uid) }) end
  return (not has or Bridge.inventory.take(src, has.slot, row.uid)) and bringBack(src, s, row)
end

function Worn.bag(src)
  local s = current(src)
  for _ = 1, s and LOAD_TRIES or 0 do
    local list = Bridge.inventory.list(src)
    if list then return list end
    Wait(500)
    if current(src) ~= s then return nil end
  end
end

function Worn.settle(src)
  local s = current(src)
  if not s or #s.loose == 0 then return end
  local list = Worn.bag(src)
  if not list then return end
  local has, left = {}, {}
  for _, x in ipairs(list) do has[x.piece.uid] = x end
  for _, row in ipairs(s.loose) do
    if not settleRow(src, s, row, has[row.uid]) then left[#left + 1] = row end
    if current(src) ~= s then return end
  end
  s.loose = left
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
  local s, out = current(src), {}
  for key, x in pairs(wornFor(src)) do
    out[key] = { id = numberOf(src, s.slots[key].uid), img = x.img, label = x.label, desc = x.desc }
  end
  return out
end

local function textOf(v) return type(v) == 'string' and #v <= MAX_TEXT and v or nil end

local function listFor(src)
  local out = {}
  for _, x in ipairs(Bridge.inventory.list(src) or {}) do
    local p = Pieces.sound(x.piece) and Pieces.now(x.piece)
    if p then
      local cat = Pieces.CAT[Pieces.SLOT[p.slot].cats[1]]
      out[#out + 1] = { id = numberOf(src, p.uid), slot = x.slot, key = p.slot, label = textOf(p.label) or cat.label, desc = textOf(p.description),
        img = p.image and Pieces.image(p.g, p.coll, cat.prefix, p.li) or nil, other = p.g ~= Worn.genderOf(src) or nil }
    end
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
    if Bridge.closed or not s then return end
    local keep = {}
    for _, row in ipairs(s.loose) do
      if not awaySince[row.uid] then keep[#keep + 1] = row.uid end
    end
    DB.wornAwayDelete(charId or s.charId, keep)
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
