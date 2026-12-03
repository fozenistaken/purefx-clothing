local RES = GetCurrentResourceName()
local CHUNK = 200

Records = {}

local function copy(piece)
  local out = {}
  for k, v in pairs(piece) do out[k] = v end
  return out
end

local function stampOf(item) return type(item.stamp) == 'string' and item.stamp or '' end

local function goodUid(uid) return type(uid) == 'string' and #uid <= 16 and uid:match('^%w+$') ~= nil end

function Records.stamp() return ('%08x%08x'):format(math.random(0, 0xffffffff), math.random(0, 0xffffffff)) end

function Records.fresh(piece)
  local out = copy(piece)
  out.stamp = Records.stamp()
  return out
end

function Records.same(a, b) return a.uid == b.uid and stampOf(a) == stampOf(b) end

function Records.save(pieces) return #pieces == 0 or DB.run({ DB.q.madeAdd(pieces) }) end

function Records.drop(pieces)
  local queries = {}
  for i, piece in ipairs(pieces) do queries[i] = DB.q.madeDrop(piece.uid) end
  return #queries == 0 or DB.run(queries)
end

function Records.real(item)
  if not goodUid(item.uid) then return nil, 'fake' end
  local row = DB.made(item.uid)
  if row then
    if not Records.same(row, item) then return nil, 'stale' end
    local out = copy(row.piece)
    out.uid, out.stamp = row.uid, row.stamp
    return out
  end
  if not Bridge.inventory.sealed or not Pieces.sound(item) then return nil, 'fake' end
  local out = copy(item)
  out.stamp = stampOf(item)
  if not DB.run({ DB.q.madePut(out.uid, out.stamp, out) }) then return nil, 'failed' end
  return out
end

local function collect(add)
  for _, t in ipairs(Bridge.inventory.savedIn()) do
    for _, row in ipairs(DB.rows(t.table, { t.column }, t.column, ('%%"%s"%%'):format(Config.ItemName))) do
      local ok, items = pcall(json.decode, row[t.column])
      for _, it in pairs(ok and type(items) == 'table' and items or {}) do
        if type(it) == 'table' and it.name == Config.ItemName then add(it[t.meta]) end
      end
    end
  end
  for _, src in ipairs(Bridge.framework.players()) do
    for _, x in ipairs(Bridge.inventory.list(src) or {}) do add(x.piece) end
  end
end

function Records.import()
  local name = Bridge.names.inventory
  if Bridge.inventory.sealed or DB.imported(name) then return true end
  local seen, list = {}, {}
  local ok = pcall(collect, function(piece)
    if type(piece) ~= 'table' or not goodUid(piece.uid) or seen[piece.uid] or not Pieces.sound(piece) then return end
    seen[piece.uid] = true
    local out = copy(piece)
    out.stamp = stampOf(piece)
    list[#list + 1] = out
  end)
  if not ok then return false end
  local queries = {}
  for i = 1, #list, CHUNK do queries[#queries + 1] = DB.q.madeKeep(table.move(list, i, math.min(i + CHUNK - 1, #list), 1, {})) end
  queries[#queries + 1] = DB.q.importDone(name)
  if not DB.run(queries) then return false end
  print(('[%s] %d clothing items that players already had in %s are now on record'):format(RES, #list, name))
  return true
end
