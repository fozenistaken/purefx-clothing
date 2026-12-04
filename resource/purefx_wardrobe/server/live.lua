local RES = GetCurrentResourceName()

local function send(kind, id, row) TriggerClientEvent(RES .. ':live', -1, kind, id, row) end

function Live.tell(kind, id) send(kind, id, nil) end

function Live.load() Live.putAll(DB.live()) end

function Live.set(kind, id, row)
  if not DB.liveSet(kind, id, row) then return false end
  Live.put(kind, id, row)
  send(kind, id, row)
  return true
end

function Live.drop(kind, id)
  if not DB.liveDrop(kind, id) then return false end
  Live.put(kind, id, nil)
  send(kind, id, nil)
  return true
end

function Live.setMany(kind, rows)
  local queries = {}
  for id, row in pairs(rows) do queries[#queries + 1] = row and DB.q.livePut(kind, id, row) or DB.q.liveDrop(kind, id) end
  if not DB.run(queries) then return false end
  Live.putMany(kind, rows)
  TriggerClientEvent(RES .. ':liveMany', -1, kind, rows)
  return true
end

local lent = {}

function Live.lend(kind, owner, name, row)
  local id = ('script:%s:%s'):format(owner, name)
  lent[owner] = lent[owner] or {}
  lent[owner][id] = row and kind or nil
  Live.put(kind, id, row)
  send(kind, id, row)
  return id
end

AddEventHandler('onResourceStop', function(owner)
  for id, kind in pairs(lent[owner] or {}) do
    Live.put(kind, id, nil)
    send(kind, id, nil)
  end
  lent[owner] = nil
end)

Audit = {}

local MOST = 20

function Audit.person(src)
  return { name = Bridge.framework.getName(src), char = Bridge.framework.getCharId(src) }
end

function Audit.admin(src) return ('%s (%s)'):format(Bridge.framework.getName(src), Bridge.framework.getCharId(src) or src) end

function Audit.add(who, what, args, target, note)
  local detail = { target = target, note = note }
  for i = 1, args.n do
    local v = args[i]
    if type(v) == 'table' and #v > MOST then v = { count = #v, first = table.move(v, 1, MOST, 1, {}) } end
    if v ~= nil then detail[tostring(i)] = v end
  end
  DB.auditAdd(who, what, detail)
end

Bridge.onReady(function()
  Bridge.ui.register('live', { rate = 500, dead = true }, function()
    local out = {}
    for _, kind in ipairs({ 'piece', 'store', 'room', 'setting', 'barber', 'surgeon', 'tattoo' }) do out[kind] = Live.all(kind) end
    return out
  end)
end)
