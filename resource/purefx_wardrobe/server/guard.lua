local RES = GetCurrentResourceName()

Guard = {}

local locks, last = {}, {}

function Guard.lock(src, fn)
  if locks[src] then return false, 'busy' end
  local mine = {}
  locks[src] = mine
  local res = table.pack(pcall(fn))
  if locks[src] == mine then locks[src] = nil end
  if not res[1] then
    print(('^1[%s] %s^0'):format(RES, tostring(res[2])))
    return false, 'failed'
  end
  return true, table.unpack(res, 2, res.n)
end

function Guard.locked(fn)
  return function(src, ...)
    local args = table.pack(...)
    local ok, done, what = Guard.lock(src, function() return fn(src, table.unpack(args, 1, args.n)) end)
    if not ok then return false, done end
    return done, what
  end
end

function Guard.rate(src, key, ms)
  local mine = last[src] or {}
  last[src] = mine
  local now = GetGameTimer()
  if mine[key] and now - mine[key] < ms then return false end
  mine[key] = now
  return true
end

function Guard.before(what, src, data)
  TriggerEvent(('%s:before:%s'):format(RES, what), src, data)
  return not WasEventCanceled()
end

function Guard.after(what, src, data) TriggerEvent(('%s:after:%s'):format(RES, what), src, data) end

function Guard.drop(src)
  locks[src] = nil
  last[src] = nil
end

AddEventHandler('playerDropped', function() Guard.drop(source) end)
