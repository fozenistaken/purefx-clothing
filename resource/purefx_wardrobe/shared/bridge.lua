local RES = GetCurrentResourceName()
local STATE = RES .. ':bridge'

Bridge = {}

Bridge.CONTRACT = {
  framework = {
    server = { 'getCharId', 'isCurrent', 'getMoney', 'charge', 'refund', 'getJob', 'hasJob', 'isAdmin', 'players', 'onLoaded', 'onUnloaded', 'ensureTable', 'getName', 'isDown' },
    client = { 'isLoaded', 'onLoaded', 'onUnloaded', 'getJob', 'onJob', 'isBusy' },
  },
  inventory = {
    server = { 'ready', 'add', 'take', 'get', 'list', 'canCarry', 'onUse', 'commit', 'savedIn' },
    client = {},
  },
  creator = {
    server = {},
    client = { 'onDone', 'onApplied', 'isOpen', 'canReopen', 'reopen' },
  },
  ui = {
    server = { 'register', 'notify', 'command' },
    client = { 'call', 'notify', 'spot', 'blips', 'screen', 'onPedChanged', 'clearPrompt' },
  },
}

local ORDER = {
  framework = { { 'whip_core', 'whip' }, { 'qbx_core', 'qbox' }, { 'qb-core', 'qbcore' }, { 'es_extended', 'esx' }, { 'ox_core', 'ox_core' } },
  inventory = { { 'ox_inventory', 'ox_inventory' }, { 'qb-inventory', 'qb-inventory' } },
  creator = {
    { 'illenium-appearance', 'illenium-appearance' }, { 'fivem-appearance', 'fivem-appearance' },
    { 'qb-clothing', 'qb-clothing' }, { 'esx_skin', 'esx_skin' },
  },
}

local KNOWN = {
  framework = { whip = true, qbox = true, qbcore = true, esx = true, ox_core = true },
  inventory = { ox_inventory = true, ['qb-inventory'] = true, whip = true, none = true },
  creator = { ['illenium-appearance'] = true, ['fivem-appearance'] = true, ['qb-clothing'] = true, esx_skin = true, whip = true, purefx = true, none = true },
}

local function choose(part, wanted, isStarted)
  if wanted and wanted ~= 'auto' then
    if not KNOWN[part][wanted] then return nil, ("config: there is no %s bridge called '%s'"):format(part, tostring(wanted)) end
    return wanted
  end
  for _, e in ipairs(ORDER[part]) do
    if isStarted(e[1]) then return e[2] end
  end
end

function Bridge.pick(config, isStarted)
  local framework, why = choose('framework', config.Framework, isStarted)
  if not framework then return nil, why or 'no supported framework is running (qbx_core, qb-core, es_extended, ox_core or whip_core); start it before this resource' end

  local inventory, creator
  if config.Items == false then
    inventory = 'none'
  elseif framework == 'whip' and (config.Inventory or 'auto') == 'auto' then
    inventory = 'whip'
  else
    inventory, why = choose('inventory', config.Inventory, isStarted)
    if why then return nil, why end
    if not inventory then
      if config.Items == true then return nil, 'Config.Items is true, but no supported inventory is running (ox_inventory or qb-inventory)' end
      inventory = 'none'
    end
  end

  if framework == 'whip' and (config.Creator or 'auto') == 'auto' then
    creator = 'whip'
  else
    creator, why = choose('creator', config.Creator, isStarted)
    if why then return nil, why end
  end

  return { framework = framework, inventory = inventory, creator = creator or 'none', ui = framework == 'whip' and 'whip' or 'oxlib' }
end

function Bridge.checkPart(part, impl, side)
  for _, name in ipairs(Bridge.CONTRACT[part][side]) do
    if not (impl and impl[name]) then return false, part .. '.' .. name end
  end
  return true
end

function Bridge.check(parts, side)
  for _, part in ipairs({ 'framework', 'inventory', 'creator', 'ui' }) do
    local ok, missing = Bridge.checkPart(part, parts[part], side)
    if not ok then return false, missing end
  end
  return true
end

local defs = { framework = {}, inventory = {}, creator = {}, ui = {} }

function Bridge.define(part, name, def) defs[part][name] = def end

function Bridge.build(part, name, side)
  local def = defs[part][name]
  if not def then return nil end
  return def[side] and def[side]() or {}
end

local waiting, ready = {}, false

function Bridge.onReady(fn)
  if ready then fn() else waiting[#waiting + 1] = fn end
end

local function say(text) print(('^1[%s] %s^0'):format(RES, text)) end

local function build(names, side)
  local parts = {}
  for part, name in pairs(names) do
    parts[part] = Bridge.build(part, name, side)
    if not parts[part] then
      say(('the %s bridge "%s" is not in this package'):format(part, name))
      return false
    end
  end
  local ok, missing = Bridge.check(parts, side)
  if not ok then
    say(('bridge function missing: %s'):format(missing))
    return false
  end
  for part, impl in pairs(parts) do Bridge[part] = impl end
  Bridge.names = names
  return true
end

local function run()
  ready = true
  for _, fn in ipairs(waiting) do fn() end
  waiting = {}
end

function Bridge.start()
  if not IsDuplicityVersion() then
    local names = GlobalState[STATE]
    while not names do
      Wait(100)
      names = GlobalState[STATE]
    end
    if not build(names, 'client') then return false end
    run()
    return true
  end
  local names, why = Bridge.pick(Config, function(n)
    local s = GetResourceState(n)
    return s == 'started' or s == 'starting'
  end)
  if not names then
    say(why)
    return false
  end
  if not build(names, 'server') then return false end
  local register = Bridge.ui.register
  Bridge.ui.register = function(name, opts, fn)
    register(name, opts, function(...)
      if Bridge.closed and not opts.always then return false, 'not_now' end
      if not opts.dead and Bridge.framework.isDown((...)) then return false, 'not_now' end
      return fn(...)
    end)
  end
  GlobalState[STATE] = names
  run()
  return true
end
