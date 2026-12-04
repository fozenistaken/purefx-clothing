local json = require('json')
local H = { tests = {}, nuiBad = {}, nuiSeen = {}, resource = HERE .. '../../resource/purefx_wardrobe/' }

local function readFile(path)
  local f = io.open(path, 'rb')
  if not f then return nil end
  local s = f:read('a')
  f:close()
  return s
end
H.readFile = readFile

local function joaat(s)
  local h = 0
  s = s:lower()
  for i = 1, #s do
    h = (h + s:byte(i)) & 0xffffffff
    h = (h + (h << 10)) & 0xffffffff
    h = h ~ (h >> 6)
  end
  h = (h + (h << 3)) & 0xffffffff
  h = h ~ (h >> 11)
  return (h + (h << 15)) & 0xffffffff
end
H.joaat = joaat

local VEC = {}
VEC.__index = function(v, k)
  if k == 'xyz' then return setmetatable({ x = v.x, y = v.y, z = v.z }, VEC) end
end
VEC.__sub = function(a, b) return setmetatable({ x = a.x - b.x, y = a.y - b.y, z = (a.z or 0) - (b.z or 0) }, VEC) end
VEC.__len = function(v) return math.sqrt(v.x ^ 2 + v.y ^ 2 + (v.z or 0) ^ 2) end

function H.vec(x, y, z, w) return setmetatable({ x = x, y = y, z = z, w = w }, VEC) end

local function hashes(src)
  local out, i = {}, 1
  while i <= #src do
    local c = src:sub(i, i)
    local stop
    if src:find('^%-%-', i) and not src:find('^%-%-%[=*%[', i) then
      stop = (src:find('\n', i, true) or #src + 1) - 1
    elseif c == '"' or c == "'" then
      stop = i + 1
      while src:sub(stop, stop) ~= c do stop = stop + (src:byte(stop) == 92 and 2 or 1) end
    elseif src:find('^%[=*%[', i) then
      local level = src:match('^%[(=*)%[', i)
      stop = select(2, src:find(']' .. level .. ']', i, true))
    elseif c == '`' then
      local close = src:find('`', i + 1, true)
      out[#out + 1] = ('joaat(%q)'):format(src:sub(i + 1, close - 1))
      i = close + 1
    end
    if stop then
      out[#out + 1] = src:sub(i, stop)
      i = stop + 1
    elseif c ~= '`' then
      out[#out + 1] = c
      i = i + 1
    end
  end
  return table.concat(out)
end

function H.new(opts)
  opts = opts or {}
  local server = opts.side ~= 'client'
  local env = { sent = {}, toServer = {}, printed = {}, threads = {}, handlers = {}, commands = {}, nui = {}, nuiMessages = {},
    now = 1000, ownExports = {}, globalState = {} }
  for k, v in pairs(_G) do env[k] = v end
  env._G = env
  env.joaat = joaat
  env.GetHashKey = joaat
  env.json = json
  env.vector3, env.vector4, env.vec3, env.vec4 = H.vec, H.vec, H.vec, H.vec
  env.print = function(...) env.printed[#env.printed + 1] = table.concat({ ... }, ' ') end
  env.IsDuplicityVersion = function() return server end
  env.GetCurrentResourceName = function() return opts.name or 'purefx_wardrobe' end
  env.GetResourceState = function(n) return (opts.resources or {})[n] or 'missing' end
  env.GetGameTimer = function() return env.now end
  env.GlobalState = setmetatable({}, { __index = env.globalState, __newindex = function(_, k, v) env.globalState[k] = v end })
  env.LoadResourceFile = function(_, p)
    if opts.files and opts.files[p] ~= nil then return opts.files[p] or nil end
    if opts.noFiles then return nil end
    return readFile(H.resource .. p)
  end

  local function step(co, ...)
    local ok, wait = coroutine.resume(co, ...)
    if not ok then error(debug.traceback(co, tostring(wait)), 0) end
    if coroutine.status(co) ~= 'dead' then env.threads[#env.threads + 1] = { co = co, at = env.now + math.max(wait or 0, 1) } end
  end
  env.CreateThread = function(fn) step(coroutine.create(fn)) end
  env.Wait = function(ms) coroutine.yield(ms or 0) end
  env.SetTimeout = function(ms, fn) env.threads[#env.threads + 1] = { co = coroutine.create(fn), at = env.now + ms } end
  function env.advance(ms)
    local stop = env.now + ms
    while true do
      local best
      for i, t in ipairs(env.threads) do
        if t.at <= stop and (not best or t.at < env.threads[best].at) then best = i end
      end
      if not best then break end
      local t = table.remove(env.threads, best)
      env.now = math.max(env.now, t.at)
      step(t.co)
    end
    env.now = stop
  end
  function env.spawn(fn, ...)
    local out, args = { done = false }, table.pack(...)
    step(coroutine.create(function()
      out.values = table.pack(fn(table.unpack(args, 1, args.n)))
      out.done = true
    end))
    return out
  end

  env.AddEventHandler = function(n, fn)
    env.handlers[n] = env.handlers[n] or {}
    table.insert(env.handlers[n], fn)
  end
  env.RegisterNetEvent = function(n, fn) if fn then env.AddEventHandler(n, fn) end end
  env.RegisterServerEvent = env.RegisterNetEvent
  function env.fire(n, src, ...)
    for _, fn in ipairs(env.handlers[n] or {}) do
      local args = table.pack(...)
      env.source = src
      step(coroutine.create(function() fn(table.unpack(args, 1, args.n)) end))
    end
  end
  local canceled = false
  env.TriggerEvent = function(n, ...)
    canceled = false
    env.fire(n, '', ...)
  end
  env.CancelEvent = function() canceled = true end
  env.WasEventCanceled = function() return canceled end
  env.GetInvokingResource = function() return env.invoker end
  env.TriggerClientEvent = function(n, src, ...) env.sent[#env.sent + 1] = { name = n, src = src, args = { ... } } end
  env.TriggerServerEvent = function(n, ...) env.toServer[#env.toServer + 1] = { name = n, args = { ... } } end
  env.RegisterCommand = function(n, fn, restricted) env.commands[n] = { fn = fn, restricted = restricted } end
  env.RegisterKeyMapping = function(n, d, m, k) env.keyMapping = { n, d, m, k } end
  env.RegisterNUICallback = function(n, fn)
    env.nui[n] = function(d, cb)
      return fn(d, function(r, ...)
        H.nuiSeen[n] = true
        local ok, why = pcall(H.plain, r, n)
        if not ok then H.nuiBad[#H.nuiBad + 1] = why end
        return cb(r, ...)
      end)
    end
  end
  env.SendNUIMessage = function(m) env.nuiMessages[#env.nuiMessages + 1] = m end
  env.SetNuiFocus = function(on) env.nuiFocus = on end
  function env.callNui(n, d)
    local r
    env.spawn(env.nui[n], d or {}, function(x) r = x end)
    return r
  end
  env.exports = setmetatable({}, {
    __call = function(_, n, fn) env.ownExports[n] = fn end,
    __index = function(_, res)
      local list = (opts.exports or {})[res]
      if not list then return nil end
      return setmetatable({}, { __index = function(_, n)
        local fn = list[n]
        if not fn then error(('no such export %s in resource %s'):format(n, res), 2) end
        return function(_, ...) return fn(...) end
      end })
    end,
  })
  for k, v in pairs(opts.globals or {}) do env[k] = v end
  function env.load(path)
    local src = hashes(assert(readFile(H.resource .. path), 'no file ' .. path))
    assert(load(src, '@' .. path, 't', env))()
  end
  function env.sentTo(name)
    local out = {}
    for _, s in ipairs(env.sent) do if s.name == name then out[#out + 1] = s end end
    return out
  end
  return env
end

function H.plain(v, path)
  path = path or 'reply'
  if type(v) ~= 'table' then return end
  local ints, strs, n = 0, 0, 0
  for k, x in pairs(v) do
    if math.type(k) == 'integer' then ints, n = ints + 1, math.max(n, k)
    elseif type(k) == 'string' then strs = strs + 1
    else error(path .. ' has a ' .. type(k) .. ' key (NUI cannot convert it)', 2) end
    if type(x) == 'function' or type(x) == 'thread' then error(path .. '.' .. tostring(k) .. ' is a ' .. type(x), 2) end
  end
  if ints > 0 and strs > 0 then error(path .. ' mixes number and text keys (NUI cannot convert it)', 2) end
  if ints > 0 and n ~= ints then error(path .. ' has gaps in its number keys', 2) end
  for k, x in pairs(v) do H.plain(x, path .. '.' .. tostring(k)) end
end

function H.test(name, fn) H.tests[#H.tests + 1] = { file = H.file, name = name, fn = fn } end

local function show(v)
  if type(v) == 'table' then
    local ok, s = pcall(json.encode, v)
    return ok and s or tostring(v)
  end
  return tostring(v)
end

function H.eq(got, want, what)
  if show(got) ~= show(want) then error(('%s: got %s, want %s'):format(what or 'value', show(got), show(want)), 2) end
end

function H.ok(v, what) if not v then error((what or 'value') .. ' is not true', 2) end end

function H.no(v, what) if v then error((what or 'value') .. ' is not false: ' .. show(v), 2) end end

return H
