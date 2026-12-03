local H = require('harness')

local function manifest(file)
  local out = {}
  local env = setmetatable({}, { __index = function(_, k)
    return function(v)
      out[k] = out[k] or {}
      for _, x in ipairs(type(v) == 'table' and v or { v }) do table.insert(out[k], x) end
    end
  end })
  assert(loadfile(H.resource .. file, 't', env))()
  return out
end

local function exists(p) return H.readFile(H.resource .. p) ~= nil end

local function loadSide(e, m, side)
  for _, list in ipairs({ m.shared_scripts, m[side .. '_scripts'] }) do
    for _, f in ipairs(list) do
      if f:sub(1, 1) ~= '@' and exists(f) then e.load(f) end
    end
  end
end

local function qboxServer(over)
  local sql, calls = {}, {}
  local function q(kind) return { await = function(s) sql[#sql + 1] = s return kind == 'update' and 1 or {} end } end
  local opts = {
    resources = { qbx_core = 'started', ox_inventory = 'started' },
    exports = {
      qbx_core = { GetQBPlayers = function() return { [1] = { PlayerData = { citizenid = 'AAA' } } } end },
      ox_inventory = { Items = function() return { stack = false } end, GetInventory = function() return {} end, GetSlotsWithItem = function() return {} end },
    },
    globals = { lib = { callback = { register = function(n, fn) calls[n] = fn end }, addCommand = function() end },
      MySQL = { query = q(), update = q('update'), single = { await = function() end }, insert = q(), transaction = { await = function() return true end } },
      GetNumPlayerIndices = function() return 1 end, IsPlayerAceAllowed = function() return false end, GetPlayerPed = function(s) return s end, GetEntityModel = function() return H.joaat('mp_m_freemode_01') end },
  }
  for k, v in pairs(over or {}) do opts[k] = v end
  if over and over.online then opts.globals.GetNumPlayerIndices = function() return over.online end end
  local e = H.new(opts)
  loadSide(e, manifest('fxmanifest.lua'), 'server')
  e.advance(5000)
  return e, sql, calls
end

H.test('the server starts on Qbox: tables, prices and players already online', function()
  local e, sql, calls = qboxServer()
  local all = table.concat(sql, '\n')
  H.ok(all:find('CREATE TABLE IF NOT EXISTS `purefx_worn`', 1, true))
  H.ok(all:find('FROM `purefx_prices`', 1, true))
  H.eq(e.sentTo('purefx_wardrobe:worn')[1].src, 1)
  for _, n in ipairs({ 'wear', 'takeOff', 'strip', 'worn', 'wardrobe', 'prices', 'setPrices', 'buy', 'giftDone', 'starterNeeded', 'starter', 'room', 'roomSave', 'roomWear',
    'roomPreset', 'roomRename', 'roomDelete' }) do H.ok(calls['purefx_wardrobe:' .. n], n) end
end)

local WAITING = { ['data/migrations/index.json'] = '["20261210-141500"]', ['data/migrations/20261210-141500.json'] = '{"id":"20261210-141500","moves":[]}' }

H.test('while a clothing move waits, nothing is dressed and every request is refused', function()
  local e, sql, calls = qboxServer({ files = WAITING })
  H.eq(#e.sentTo('purefx_wardrobe:worn'), 0)
  H.no(table.concat(sql, '\n'):find('FROM `purefx_prices`', 1, true))
  for n, fn in pairs(calls) do
    local ok, why = fn(1)
    H.eq({ ok, why }, { false, n == 'purefx_wardrobe:admin' and 'not_allowed' or 'not_now' }, n)
  end
  e.fire('QBCore:Server:PlayerLoaded', '', { PlayerData = { source = 2, citizenid = 'BBB' } })
  e.advance(5000)
  H.eq(#e.sentTo('purefx_wardrobe:worn'), 0)
  local before = #sql
  e.fire('qbx_core:server:playerLoggedOut', '', 2)
  H.eq(#sql, before, 'logging out deletes nothing')
end)

H.test('after the move the server opens and answers again', function()
  local e, sql, calls = qboxServer({ files = WAITING, online = 0 })
  H.ok(table.concat(sql, '\n'):find('FROM `purefx_prices`', 1, true))
  H.ok(type(calls['purefx_wardrobe:prices'](1)) == 'table')
  H.no(e.Bridge.closed)
end)

H.test('without moves the requests are answered', function()
  local _, _, calls = qboxServer()
  H.ok(type(calls['purefx_wardrobe:prices'](1)) == 'table')
end)

H.test('a missing inventory item is named at start', function()
  local e = qboxServer({ exports = {
    qbx_core = { GetQBPlayers = function() return {} end },
    ox_inventory = { Items = function() return nil end },
  } })
  H.ok(table.concat(e.printed, '\n'):find("no item 'clothing'", 1, true))
end)

H.test('without a framework the server does nothing and says why', function()
  local e, sql = qboxServer({ resources = {} })
  H.eq(#sql, 0)
  H.ok(table.concat(e.printed, '\n'):find('framework'))
end)

H.test('every file the manifest names exists, except the ones Export writes', function()
  local missing = {}
  for _, file in ipairs({ 'fxmanifest.lua', 'fxmanifest.whip.lua' }) do
    if exists(file) then
      local m = manifest(file)
      for _, list in pairs(m) do
        for _, f in ipairs(list) do
          if type(f) == 'string' and f:find('%.%w+$') and not f:find('[@*]') and not f:find('^html/pics') and f:find('/') and not exists(f) then missing[#missing + 1] = f end
        end
      end
    end
  end
  H.eq(missing, {})
end)

H.test('a player who is down can buy, wear and take off nothing, and still sees the first outfit', function()
  local meta = { isdead = true }
  local e, _, calls = qboxServer({ exports = {
    qbx_core = { GetQBPlayers = function() return { [1] = { PlayerData = { citizenid = 'AAA' } } } end, GetPlayer = function() return { PlayerData = { metadata = meta } } end },
    ox_inventory = { Items = function() return { stack = false } end, GetInventory = function() return {} end, GetSlotsWithItem = function() return {} end },
  } })
  local function ask(n)
    e.advance(2000)
    return { calls['purefx_wardrobe:' .. n](1) }
  end
  for _, k in ipairs({ 'isdead', 'inlaststand', 'ishandcuffed' }) do
    for x in pairs(meta) do meta[x] = nil end
    meta[k] = true
    for _, n in ipairs({ 'wear', 'takeOff', 'strip', 'buy', 'wardrobe', 'room', 'roomSave', 'people', 'ask' }) do H.eq(ask(n), { false, 'not_now' }, k .. ' ' .. n) end
    H.eq(type(ask('prices')[1]), 'table')
    H.no(ask('starter')[2] == 'not_now')
  end
  meta.ishandcuffed = nil
  H.no(ask('wear')[2] == 'not_now')
end)

H.test('the script opens only after the items players already had are on record', function()
  local e = H.new()
  local tries, loaded = 0, 0
  e.Bridge = { onReady = function(fn) fn() end, start = function() end, inventory = { ready = function() return true end }, framework = { players = function() return { 1 } end } }
  e.DB, e.Live, e.Prices = { ensure = function() end }, { load = function() end }, { load = function() end }
  e.Remap = { run = function() return true end }
  e.Worn = { load = function() loaded = loaded + 1 end }
  e.Records = { import = function()
    tries = tries + 1
    return tries == 3
  end }
  e.load('server/main.lua')
  e.advance(1000)
  H.eq({ e.Bridge.closed, tries, loaded }, { true, 1, 0 })
  e.advance(59500)
  H.eq({ e.Bridge.closed, tries, loaded }, { false, 3, 1 })
end)
