local H = require('harness')

local function env(resources, config, side)
  local e = H.new({ resources = resources, side = side })
  e.Config = config or { Framework = 'auto', Inventory = 'auto', Creator = 'auto', Items = 'auto' }
  e.load('shared/bridge.lua')
  return e
end

local function pick(resources, config)
  local e = env(resources, config)
  return e.Bridge.pick(e.Config, function(n) return (resources or {})[n] == 'started' end)
end

local function on(...)
  local out = {}
  for _, n in ipairs({ ... }) do out[n] = 'started' end
  return out
end

H.test('auto picks Qbox when Qbox also answers as qb-core', function()
  H.eq(pick(on('qbx_core', 'qb-core', 'ox_inventory', 'illenium-appearance')),
    { framework = 'qbox', inventory = 'ox_inventory', creator = 'illenium-appearance', ui = 'oxlib' })
end)

H.test('auto picks QBCore with its own inventory and clothing', function()
  H.eq(pick(on('qb-core', 'qb-inventory', 'qb-clothing')),
    { framework = 'qbcore', inventory = 'qb-inventory', creator = 'qb-clothing', ui = 'oxlib' })
end)

H.test('auto picks ox_core with ox_inventory, after the other frameworks', function()
  H.eq(pick(on('ox_core', 'ox_inventory', 'illenium-appearance')),
    { framework = 'ox_core', inventory = 'ox_inventory', creator = 'illenium-appearance', ui = 'oxlib' })
  H.eq(pick(on('es_extended', 'ox_core', 'ox_inventory')).framework, 'esx')
  H.eq(pick(on('ox_inventory'), { Framework = 'ox_core', Inventory = 'auto', Creator = 'auto', Items = 'auto' }).framework, 'ox_core')
end)

H.test('WHIP brings its own inventory, creator and ui', function()
  H.eq(pick(on('whip_core', 'ox_inventory')), { framework = 'whip', inventory = 'whip', creator = 'whip', ui = 'whip' })
end)

H.test('a name in the config wins', function()
  H.eq(pick(on('qbx_core', 'ox_inventory', 'illenium-appearance', 'fivem-appearance'),
    { Framework = 'qbcore', Inventory = 'none', Creator = 'fivem-appearance', Items = 'auto' }),
    { framework = 'qbcore', inventory = 'none', creator = 'fivem-appearance', ui = 'oxlib' })
end)

H.test('ESX without ox_inventory: items are off on auto', function()
  H.eq(pick(on('es_extended', 'esx_skin')).inventory, 'none')
end)

H.test('ESX without ox_inventory: asking for items is an error', function()
  local p, why = pick(on('es_extended'), { Framework = 'auto', Inventory = 'auto', Creator = 'auto', Items = true })
  H.no(p)
  H.ok(why:find('Config.Items', 1, true), why)
end)

H.test('items off in the config use no inventory', function()
  H.eq(pick(on('qbx_core', 'ox_inventory'), { Framework = 'auto', Inventory = 'auto', Creator = 'auto', Items = false }).inventory, 'none')
end)

H.test('no framework: nothing is picked and the reason says so', function()
  local p, why = pick({})
  H.no(p)
  H.ok(why:find('framework'), why)
end)

H.test('no creator is fine', function()
  H.eq(pick(on('qbx_core', 'ox_inventory')).creator, 'none')
end)

H.test('an unknown name in the config is an error', function()
  local p, why = pick(on('qbx_core'), { Framework = 'vrp', Inventory = 'auto', Creator = 'auto', Items = 'auto' })
  H.no(p)
  H.ok(why:find('vrp'), why)
end)

local PARTS = { framework = 'qbox', inventory = 'ox_inventory', creator = 'none', ui = 'oxlib' }

local function full(e, part, side)
  local impl = {}
  for _, n in ipairs(e.Bridge.CONTRACT[part][side]) do impl[n] = function() end end
  return impl
end

local function defineAll(e)
  for part, name in pairs(PARTS) do
    e.Bridge.define(part, name, { version = '1', server = function() return full(e, part, 'server') end, client = function() return full(e, part, 'client') end })
  end
end

H.test('check names the missing function', function()
  local e = env()
  local parts = {}
  for part in pairs(PARTS) do parts[part] = full(e, part, 'server') end
  H.ok(e.Bridge.check(parts, 'server'))
  parts.framework.charge = nil
  local ok, missing = e.Bridge.check(parts, 'server')
  H.no(ok)
  H.eq(missing, 'framework.charge')
end)

H.test('the server start publishes the choice and runs what waits for it', function()
  local e = env(on('qbx_core', 'ox_inventory'))
  defineAll(e)
  local ran = 0
  e.Bridge.onReady(function() ran = ran + 1 end)
  H.eq(ran, 0)
  H.ok(e.Bridge.start())
  H.eq(ran, 1)
  e.Bridge.onReady(function() ran = ran + 1 end)
  H.eq(ran, 2)
  H.eq(e.globalState['purefx_wardrobe:bridge'].framework, 'qbox')
  H.ok(e.Bridge.framework.getCharId)
end)

H.test('a start that finds nothing prints one line and runs nothing', function()
  local e = env({})
  local ran = false
  e.Bridge.onReady(function() ran = true end)
  H.no(e.Bridge.start())
  H.no(ran)
  H.eq(#e.printed, 1)
end)

H.test('the client waits for the choice the server published', function()
  local e = env(nil, {}, 'client')
  defineAll(e)
  local ran = false
  e.Bridge.onReady(function() ran = true end)
  e.spawn(e.Bridge.start)
  e.advance(500)
  H.no(ran)
  e.globalState['purefx_wardrobe:bridge'] = PARTS
  e.advance(500)
  H.ok(ran)
end)

H.test('an inventory counts as sealed only where its clients cannot write items', function()
  for name, sealed in pairs({ ox_inventory = true, whip = true, none = true, ['qb-inventory'] = false }) do
    H.eq(H.readFile(H.resource .. 'bridge/inventory/' .. name .. '.lua'):find('sealed = true', 1, true) ~= nil, sealed, name)
  end
end)
