local RES = GetCurrentResourceName()
local FOLDER = 'data/migrations/'
local SEEN = RES .. ':seen'
local HOLD = 250

Remap = {}

local PREFIX_PART, PART_PREFIX, NAMED, LOOK = {}, {}, { undershirt = '8', arms = '3' }, {}
for _, c in ipairs(Config.Categories) do
  PREFIX_PART[c.prefix] = Pieces.partOf(c)
  PART_PREFIX[Pieces.partOf(c)] = c.prefix
end
for _, s in ipairs(Config.WornSlots) do NAMED[s.key] = Pieces.partOf(s) end
for _, part in pairs(NAMED) do LOOK[part] = true end

local PROPS = { p0 = true, p1 = true, p2 = true, p6 = true, p7 = true }

local working, closed = false, { why = 'starting' }

local function say(text, ...) print(('^1[%s] %s^0'):format(RES, text:format(...))) end

local function validId(id) return type(id) == 'string' and id:match('^%d%d%d%d%d%d%d%d%-%d%d%d%d%d%d$') ~= nil end

local function decode(text)
  local ok, d = pcall(json.decode, text)
  return ok and type(d) == 'table' and d or nil
end

local function listed()
  local raw = LoadResourceFile(RES, FOLDER .. 'index.json')
  if not raw then return {} end
  local d = decode(raw)
  if not d or (next(d) ~= nil and #d == 0) then return nil end
  for _, id in ipairs(d) do
    if not validId(id) then return nil end
  end
  table.sort(d)
  return d
end

local function partOf(slot)
  if type(slot) == 'string' then return PROPS[slot] and slot or nil end
  local c = Pieces.whole(slot, 0, 11)
  return c and tostring(c)
end

local function place(v)
  if type(v) ~= 'table' then return nil end
  local coll, li = Pieces.coll(v[1]), Pieces.whole(v[2], 0, 4095)
  return coll and li and { coll, li }
end

local function read(id)
  local d = decode(LoadResourceFile(RES, ('%s%s.json'):format(FOLDER, id)) or '')
  if not d or d.id ~= id or type(d.moves) ~= 'table' or (d.slotMoves ~= nil and type(d.slotMoves) ~= 'table') then return nil end
  local map = { m = {}, f = {} }
  local function add(x, changes)
    if type(x) ~= 'table' then return false end
    local list, part, from, to = map[x.g], partOf(x.slot), place(x.from), place(x.to)
    if not list or not part or not from or not to then return false end
    to.part = part
    if changes then
      to.part = partOf(x.toSlot)
      if not to.part or to.part == part then return false end
    end
    list[part] = list[part] or {}
    local k = Pieces.key(from[1], from[2])
    if list[part][k] then return false end
    list[part][k] = to
    return true
  end
  for _, x in ipairs(d.moves) do
    if not add(x, false) then return nil end
  end
  for _, x in ipairs(d.slotMoves or {}) do
    if not add(x, true) then return nil end
  end
  map.left, map.loose, map.looks = 0, 0, {}
  return map
end

local function moved(map, g, part, coll, li)
  local list = map[g] and map[g][part]
  return list and type(coll) == 'string' and Pieces.whole(li, 0, 4095) and list[Pieces.key(coll, li)] or nil
end

local function movePiece(map, p)
  local def = type(p) == 'table' and Pieces.SLOT[p.slot]
  local to = def and moved(map, p.g, Pieces.partOf(def), p.coll, p.li)
  if not to then return 0 end
  if Pieces.relocate(p, to.part, to[1], to[2]) then return 1 end
  map.left = map.left + 1
  return 0
end

local function moveFirst(map, list)
  local n, front, rest = 0, {}, {}
  for _, p in ipairs(list) do
    local slot = type(p) == 'table' and p.slot
    n = n + movePiece(map, p)
    local into = type(p) == 'table' and p.slot ~= slot and front or rest
    into[#into + 1] = p
  end
  for i, p in ipairs(front) do list[i] = p end
  for i, p in ipairs(rest) do list[#front + i] = p end
  return n
end

local function moveItems(map, list, meta)
  local n = 0
  for _, it in pairs(list) do
    if type(it) == 'table' and it.name == Config.ItemName then n = n + movePiece(map, it[meta]) end
  end
  return n
end

local function moveDeep(map, v)
  if type(v) ~= 'table' then return 0 end
  local n = movePiece(map, v)
  for _, x in pairs(v) do n = n + moveDeep(map, x) end
  return n
end

local function nothing(g, part)
  if PROPS[part] then return { '', -1, 0 } end
  local li
  if part == '8' then li = Config.NoUndershirt[g] elseif part == '3' then li = Config.BareArms[g] else li = (Config.Off[g] or {})[tonumber(part)] end
  return li and { '', li, 0 } or nil
end

local function isNothing(g, part, v)
  if v == nil then return true end
  local bare = nothing(g, part)
  return type(v) == 'table' and bare ~= nil and v[1] == bare[1] and v[2] == bare[2]
end

local function moveLook(map, row, look)
  local g, n, gone, left = row.model, 0, {}, false
  for part, v in pairs(look) do
    local to = type(v) == 'table' and moved(map, g, part, v[1], v[2])
    if to and to.part == part then
      v[1], v[2] = to[1], to[2]
      n = n + 1
    elseif to and LOOK[to.part] then
      gone[#gone + 1] = { from = part, to = to.part, v = { to[1], to[2], v[3] } }
    end
  end
  table.sort(gone, function(a, b) return a.from < b.from end)
  for _, x in ipairs(gone) do look[x.from] = nothing(g, x.from) end
  for _, x in ipairs(gone) do
    if isNothing(g, x.to, look[x.to]) then look[x.to] = x.v else left = true end
  end
  for _, x in ipairs(gone) do
    if x.from == '11' and look['3'] and isNothing(g, '11', look['11']) then look['3'] = nothing(g, '3') end
  end
  if left then map.looks[#map.looks + 1] = tostring(row.id) end
  return n + #gone
end

local function moveKey(map, key)
  local g, coll, prefix, li, rest = key:match('^([mf])|([%w_]*)|([%w_]+)|(%d+)(.*)$')
  local to = g and moved(map, g, PREFIX_PART[prefix], coll, math.tointeger(tonumber(li)))
  local now = to and PART_PREFIX[to.part]
  return now and ('%s|%s|%s|%d%s'):format(g, to[1]:lower(), now, to[2], rest) or nil
end

local function rowKey(keys, row)
  local out = {}
  for _, k in ipairs(keys) do out[k] = row[k] end
  return out
end

local function moveTable(id, t, queries, change)
  local columns = { t.column }
  for _, k in ipairs(t.keys) do columns[#columns + 1] = k end
  if t.also then columns[#columns + 1] = t.also end
  local total = 0
  for _, row in ipairs(DB.rows(t.table, columns, t.column, t.like)) do
    local text = row[t.column]
    if type(text) == 'string' and text ~= '' then
      local data = decode(text)
      if not data then
        say('%s: %s %s cannot be read, it was left as it is', id, t.table, json.encode(rowKey(t.keys, row)))
      else
        local n = change(data, row)
        if n > 0 then
          total = total + n
          queries[#queries + 1] = DB.q.backup(id, t.table, rowKey(t.keys, row), t.column, text)
          queries[#queries + 1] = DB.q.replace(t.table, t.keys, t.column, row, json.encode(data))
        end
      end
    end
  end
  return total
end

local function moveWorn(id, map, queries)
  local slots = {}
  local n = moveTable(id, { table = 'purefx_worn', column = 'piece', keys = { 'uid' } }, queries, function(data, row)
    local slot = data.slot
    local count = movePiece(map, data)
    if data.slot ~= slot then slots[row.uid] = data.slot end
    return count
  end)
  if not next(slots) then return n end
  local taken, moving = {}, {}
  for _, row in ipairs(DB.rows('purefx_worn', { 'uid', 'char_id', 'slot' })) do
    if row.slot then
      taken[row.char_id] = taken[row.char_id] or {}
      if slots[row.uid] then moving[#moving + 1] = row else taken[row.char_id][row.slot] = true end
    end
  end
  table.sort(moving, function(a, b) return a.uid < b.uid end)
  for _, row in ipairs(moving) do
    queries[#queries + 1] = DB.q.backup(id, 'purefx_worn', { uid = row.uid }, 'slot', row.slot)
    queries[#queries + 1] = DB.q.wornAway(row.uid, row.char_id)
  end
  for _, row in ipairs(moving) do
    local slot, full = slots[row.uid], taken[row.char_id]
    local clash = Pieces.CLASH[slot]
    if full[slot] or (clash and full[clash]) then
      map.loose = map.loose + 1
      queries[#queries + 1] = DB.q.backup(id, 'purefx_worn', { uid = row.uid }, 'parked', 0)
      queries[#queries + 1] = DB.q.replace('purefx_worn', { 'uid' }, 'parked', row, 1)
    else
      full[slot] = true
      queries[#queries + 1] = DB.q.replace('purefx_worn', { 'uid' }, 'slot', row, slot)
    end
  end
  return n
end

local function movePrices(id, map, queries)
  local saved, from, n = DB.prices(), {}, 0
  for key in pairs(saved) do from[#from + 1] = key end
  table.sort(from)
  local put = {}
  for _, key in ipairs(from) do
    local to = moveKey(map, key)
    if to and to ~= key then
      n = n + 1
      queries[#queries + 1] = DB.q.backup(id, 'purefx_prices', { key = key }, 'price', saved[key])
      queries[#queries + 1] = DB.q.priceDrop(key)
      put[#put + 1] = DB.q.priceKeep(to, saved[key])
    end
  end
  for _, x in ipairs(put) do queries[#queries + 1] = x end
  return n
end

local function nameOf(g, part, coll, li)
  if part == NAMED.undershirt then return 'undershirt' end
  if part == NAMED.arms then return 'arms' end
  return Pieces.slotAt(g, part, coll, li)
end

local function movePreset(map, p)
  local n, gone = 0, {}
  for name, v in pairs(p.pieces) do
    local to = NAMED[name] and moved(map, p.model, NAMED[name], v[1], v[2])
    if to then
      n = n + 1
      if to.part == NAMED[name] then v[1], v[2] = to[1], to[2] else gone[name] = to end
    end
  end
  for name, to in pairs(gone) do
    local v, now = p.pieces[name], nameOf(p.model, to.part, to[1], to[2])
    p.pieces[name] = nil
    if now and not p.pieces[now] then p.pieces[now] = { to[1], to[2], v[3] } end
  end
  return n
end

local function moveLivePresets(id, map, queries, row)
  local d = decode(row.data)
  if not d or type(d.value) ~= 'table' then return end
  local n = 0
  for _, list in pairs(d.value) do
    for _, p in ipairs(list) do n = n + movePreset(map, p) end
  end
  if n == 0 then return end
  queries[#queries + 1] = DB.q.backup(id, 'purefx_live', { kind = row.kind, id = row.id }, 'data', row.data)
  queries[#queries + 1] = DB.q.replace('purefx_live', { 'kind', 'id' }, 'data', row, json.encode(d))
end

local function moveLive(id, map, queries)
  local n, put = 0, {}
  for _, row in ipairs(DB.rows('purefx_live', { 'kind', 'id', 'data' })) do
    local g, coll, part, li = Pieces.splitKey(row.kind == 'piece' and row.id or '')
    local to = g and moved(map, g, part, coll, li)
    if row.kind == 'setting' and row.id == 'roomPresets' then moveLivePresets(id, map, queries, row) end
    if to then
      n = n + 1
      queries[#queries + 1] = DB.q.backup(id, 'purefx_live', { kind = row.kind, id = row.id }, 'data', row.data)
      queries[#queries + 1] = DB.q.liveDrop(row.kind, row.id)
      put[#put + 1] = DB.q.liveKeep(row.kind, Pieces.pieceKey(g, to.part, to[1], to[2]), row.data)
    end
  end
  for _, x in ipairs(put) do queries[#queries + 1] = x end
  return n
end

local function namePresets(id, map)
  for job, list in pairs(Config.RoomPresets) do
    for _, p in ipairs(list) do
      for name, v in pairs(p.pieces) do
        local to = NAMED[name] and moved(map, p.model, NAMED[name], v[1], v[2])
        if to then
          local text = ("{ '%s', %d, %d }"):format(to[1], to[2], v[3] or 0)
          if to.part == NAMED[name] then
            text = ('change %s to %s'):format(name, text)
          else
            local now = nameOf(p.model, to.part, to[1], to[2])
            text = now and ('take out %s, add %s = %s'):format(name, now, text) or ('take out %s'):format(name)
          end
          say("%s: Config.RoomPresets.%s '%s' uses a moved piece, %s", id, job, p.name, text)
        end
      end
    end
  end
end

local function apply(id)
  local map = read(id)
  if not map then return false, 'the file is missing or not valid' end
  local queries, items, worn, outfits = {}, 0, 0, 0
  for _, t in ipairs(Bridge.inventory.savedIn()) do
    local where = { table = t.table, column = t.column, keys = t.keys, like = t.like or ('%%"%s"%%'):format(Config.ItemName) }
    items = items + moveTable(id, where, queries, function(data)
      if t.deep then return moveDeep(map, data) end
      return moveItems(map, data, t.meta)
    end)
  end
  items = items + moveTable(id, { table = 'purefx_owned', column = 'piece', keys = { 'uid' } }, queries, function(data) return movePiece(map, data) end)
  moveTable(id, { table = 'purefx_made', column = 'piece', keys = { 'uid' } }, queries, function(data) return movePiece(map, data) end)
  worn = worn + moveWorn(id, map, queries)
  outfits = outfits + moveTable(id, { table = 'purefx_outfits', column = 'pieces', keys = { 'id' }, also = 'model' }, queries,
    function(data, row) return moveLook(map, row, data) end)
  outfits = outfits + moveTable(id, { table = 'purefx_starter', column = 'outfit', keys = { 'char_id' } }, queries, function(data) return moveFirst(map, data) end)
  local prices = movePrices(id, map, queries)
  moveLive(id, map, queries)
  queries[#queries + 1] = DB.q.moveDone(id)
  if GetNumPlayerIndices() > 0 then return false, 'a player came in while the saved clothes were being read' end
  if not DB.run(queries) then return false, 'the database refused it' end
  local again = Bridge.inventory.moved and Bridge.inventory.moved() == 'restart'
  print(('[%s] %s: moved %d clothing items, %d worn pieces, %d outfit pieces and %d prices to their new numbers'):format(RES, id, items, worn, outfits, prices))
  if map.left > 0 then
    say('%s: %d clothing items became a part that players do not wear as an item (undershirt or arms). They keep their old place', id, map.left)
  end
  if map.loose > 0 then
    say('%s: %d worn pieces moved to a slot that already had one; their owners get them back as items when they log in', id, map.loose)
  end
  if #map.looks > 0 then
    say('%s: saved outfits %s already had a piece in the new slot; that one stays and the moved one was left out', id, table.concat(map.looks, ', '))
  end
  namePresets(id, map)
  return true, again
end

local function run()
  local ids = listed()
  if not ids then
    say('%sindex.json cannot be read. The clothing stays closed until it is fixed', FOLDER)
    return false, { why = 'move_list' }
  end
  if #ids == 0 then return true end
  local done, waiting = DB.movesDone(), {}
  for _, id in ipairs(ids) do
    if not done[id] then waiting[#waiting + 1] = id end
    done[id] = true
  end
  if #waiting == 0 then return true end
  if GetNumPlayerIndices() > 0 or GlobalState[SEEN] then
    say('clothing has to move to new numbers (%s) and players have been on. Restart the whole server; the clothing stays closed until then',
      table.concat(waiting, ', '))
    return false, { why = 'move_players' }
  end
  local again = false
  for _, id in ipairs(waiting) do
    local ok, why = apply(id)
    if not ok then
      say('%s: %s. Nothing of it was changed; the clothing stays closed. Fix it and restart the whole server', id, why)
      return false, { why = 'move_file', id = id, detail = why }
    end
    again = again or why == true
  end
  if again then
    say('the saved clothing has its new numbers. Restart the whole server once more, so the inventory reads them; the clothing stays closed until then')
    return false, { why = 'move_again' }
  end
  return true
end

function Remap.run()
  working = true
  local ok, open, why = pcall(run)
  working = false
  closed = ok and (why or {}) or { why = 'move_failed', detail = tostring(open) }
  if not ok then say('the clothing moves failed: %s. The clothing stays closed', tostring(open)) end
  return ok and open
end

function Remap.status()
  return { files = listed() or {}, done = DB.movesDone(), why = closed.why, id = closed.id, detail = closed.detail }
end

AddEventHandler('playerConnecting', function(_, _, deferrals)
  if not working then return end
  deferrals.defer()
  Wait(0)
  while working do Wait(HOLD) end
  deferrals.done()
end)

AddEventHandler('playerJoining', function() GlobalState[SEEN] = true end)
if GetNumPlayerIndices() > 0 then GlobalState[SEEN] = true end
