local H = require('harness')

local ITEM = 'purefx_wardrobe_piece'

local function world(side, core, over)
  local S = { registered = {}, commands = {}, calls = {} }
  local e = H.new({ side = side, exports = { whip_core = core }, globals = {
    Whip = {
      register = function(fn) fn() end,
      core = setmetatable({}, { __index = function(_, n)
        return function(_, ...)
          S.calls[#S.calls + 1] = n
          if not core[n] then error('whip_core has no ' .. n, 2) end
          return core[n](...)
        end
      end }),
      command = function(n, o, fn) S.commands[n] = { o, fn } end,
    },
  } })
  for k, v in pairs(over or {}) do e[k] = v end
  e.Config = { AdminAce = 'purefx.admin', Locale = 'en', ItemName = 'clothing', ItemWeight = 200, Blip = { sprite = 73, colour = 47, scale = 0.7 } }
  e.load('shared/bridge.lua')
  e.load('shared/locale.lua')
  e.load('bridge/ui/common.lua')
  e.load('bridge/framework/common.lua')
  for _, p in ipairs({ 'framework', 'inventory', 'creator', 'ui' }) do e.load(('bridge/%s/whip.lua'):format(p)) end
  return e, S
end

local function framework(people, jobs)
  local log = {}
  local core = {
    GetPlayers = function(o) log.light = o and o.light return people end,
    GetCharId = function(src) return people[src] and people[src].charId end,
    GetPlayer = function(src) return people[src] and { fullName = 'Dee Novak' } end,
    GetPlayerCash = function(src) return people[src] and people[src].cash or 0 end,
    GetBalance = function(src) return people[src] and people[src].bank or false, 'no account' end,
    ChargePlayer = function(src, amount, o)
      log[#log + 1] = { 'charge', src, amount, o.method, o.reason }
      if not people[src] or people[src][o.method] < amount then return false, 'Not enough' end
      people[src][o.method] = people[src][o.method] - amount
      return { id = 'r1', amount = amount, method = o.method }
    end,
    RefundPlayer = function(r, amount) log[#log + 1] = { 'refund', r.id, amount } return true end,
    GetPlayerJobs = function(src) return jobs and jobs[src] or {} end,
    GetPlayerJob = function(src)
      for _, j in pairs(jobs and jobs[src] or {}) do if j.clockedOn then return j end end
    end,
    RegisterPermission = function(n, d) log.permission = { n, d.label } return true end,
    HasPermission = function(src, n) return src == 9 and n == 'purefx_wardrobe_admin' end,
    EnsureTable = function(n, sql) log[#log + 1] = { 'table', n, sql } return true end,
  }
  local e, S = world('server', core)
  return e.Bridge.build('framework', 'whip', 'server'), e, log, S, core
end

local function person(charId) return { charId = charId, cash = 100, bank = 50 } end

H.test('WHIP framework: the whole contract', function()
  local b, e = framework({})
  H.ok(e.Bridge.checkPart('framework', b, 'server'))
end)

H.test('WHIP: characters online are known after a restart, as text', function()
  local b, _, log = framework({ [1] = person(7) })
  b.ensureTable('t', 'CREATE')
  H.eq(b.getCharId(1), '7')
  H.eq(b.players(), { 1 })
  H.ok(log.light)
  H.eq(log[1], { 'table', 't', 'CREATE' })
end)

H.test('WHIP: load and logout carry the character once; test players are ignored', function()
  local b, e = framework({})
  local got = {}
  b.onLoaded(function(src, id) got[#got + 1] = 'in ' .. src .. id end)
  b.onUnloaded(function(src, id) got[#got + 1] = 'out ' .. src .. id end)
  e.fire('whip_core:player:loaded', '', { source = 1, charId = 7 })
  e.fire('whip_core:player:loaded', '', { source = 5, charId = 8, phantom = true })
  H.ok(b.isCurrent(1, '7'))
  e.fire('whip_core:player:logout', '', { source = 1, charId = 7 })
  e.fire('playerDropped', 1)
  H.eq(got, { 'in 17', 'out 17' })
end)

H.test('WHIP: charge keeps the receipt, and the refund uses it', function()
  local people = { [1] = person(7) }
  local b, _, log = framework(people)
  local r = b.charge(1, 'cash', 60, 'clothes')
  H.ok(r)
  H.eq(log[1], { 'charge', 1, 60, 'cash', 'clothes' })
  H.no(b.charge(1, 'cash', 60, 'clothes'))
  H.ok(b.refund(r, 10))
  H.eq(log[#log], { 'refund', 'r1', 10 })
  H.ok(b.refund(r))
  H.eq(log[#log], { 'refund', 'r1', 60 })
  H.eq({ b.getMoney(1, 'cash'), b.getMoney(1, 'bank'), b.getMoney(2, 'bank') }, { 40, 50, 0 })
end)

H.test('WHIP: the character name', function()
  local b = framework({ [1] = person(7) })
  H.eq({ b.getName(1), b.getName(3) }, { 'Dee Novak', '' })
end)

H.test('WHIP: a role counts as a job; duty is asked when wanted', function()
  local b = framework({}, {
    [1] = { { key = 'police', roleLevel = 2, clockedOn = true } },
    [2] = { { key = 'ems', roleLevel = 1, clockedOn = true }, { key = 'police', roleLevel = 0, clockedOn = false } },
  })
  H.eq(b.getJob(1), { name = 'police', grade = 2, onDuty = true })
  H.ok(b.hasJob(1, 'police', 2, true))
  H.no(b.hasJob(1, 'police', 3, false))
  H.no(b.hasJob(2, 'police', 0, true))
  H.ok(b.hasJob(2, 'police', 0, false))
  H.no(b.hasJob(3, 'police', 0, false))
end)

H.test('WHIP: the admin right is a WHIP permission of our own', function()
  local b, _, log = framework({})
  H.eq(log.permission, { 'purefx_wardrobe_admin', 'Clothing admin' })
  H.ok(b.isAdmin(9))
  H.no(b.isAdmin(1))
end)

local function inventory()
  local S = { slots = {}, log = {}, loaded = true, room = 5 }
  local function key(a) return a.sub .. ':' .. a.slot end
  local core = {
    RegisterItem = function(k, def) S.item = { k, def } return true end,
    RegisterUseHandler = function(k, fn) S.use = { k, fn } return true end,
    GetItemDef = function(k) return S.item and S.item[1] == k and S.item[2] or nil end,
    AddItem = function(src, item, n, meta, o)
      S.log[#S.log + 1] = { 'add', src, item, n, o.noDrop }
      if S.room == 0 then return false, 'No empty slots' end
      for i = 1, 9 do
        if not S.slots['player:' .. i] then
          S.slots['player:' .. i] = { item = item, amount = n, metadata = meta }
          return 'inventory'
        end
      end
    end,
    GetItemAt = function(a) return S.slots[key(a)] end,
    StoreRead = function(a)
      if S.oldCore then error('No such export StoreRead in resource whip_core') end
      local items = {}
      for i = 1, 9 do items[i] = S.slots[a.sub .. ':' .. i] end
      return { kind = 'player', id = a.id, sub = a.sub, slots = 9, items = items }
    end,
    StoreGive = function(a, item, n, meta, why)
      S.log[#S.log + 1] = { 'give', key(a), item, n, why }
      if S.slots[key(a)] or S.heavy then return false, 'Too heavy' end
      S.slots[key(a)] = { item = item, amount = n, metadata = meta }
      return a.slot
    end,
    StoreTake = function(a, n, o)
      S.log[#S.log + 1] = { 'take', key(a), n, o.item, o.metadata.uid }
      local x = S.slots[key(a)]
      if not x or x.item ~= o.item or x.metadata.uid ~= o.metadata.uid then return false, 'Empty slot' end
      S.slots[key(a)] = nil
      return { item = x.item, amount = n, metadata = x.metadata }
    end,
    FindAllItems = function(src, item)
      if not S.loaded then return {}, 'Player not loaded' end
      local out = {}
      for i = 1, 9 do
        local x = S.slots['player:' .. i]
        if x and x.item == item then out[#out + 1] = { item = item, amount = 1, metadata = x.metadata, addr = { kind = 'player', id = src, sub = 'player', slot = i } } end
      end
      return out
    end,
    CanFitItem = function(_, _, n) return n <= S.room, 'No room' end,
    CommitWithAction = function(q) S.ran = q return S.fails ~= true, 'Could not save that' end,
  }
  local e = world('server', core)
  return e.Bridge.build('inventory', 'whip', 'server'), S, e
end

local function piece(uid) return { uid = uid, slot = 'top', li = 1, label = 'Top 1' } end

H.test('WHIP inventory: the whole contract, and the item is declared', function()
  local b, S, e = inventory()
  H.ok(e.Bridge.checkPart('inventory', b, 'server'))
  H.ok(b.ready())
  H.eq({ S.item[1], S.item[2].stack, S.item[2].usable, S.item[2].weight }, { ITEM, false, true, 0.2 })
end)

H.test('WHIP inventory: ready waits for whip_core to take the item', function()
  local b, S, e = inventory()
  local item = S.item
  S.item = nil
  local run = e.spawn(b.ready)
  e.advance(5000)
  H.no(run.done)
  S.item = item
  e.advance(1000)
  H.ok(run.done)
  H.eq(run.values[1], true)
end)

H.test('WHIP inventory: ready gives up after two minutes and says why', function()
  local b, S, e = inventory()
  S.item = nil
  local run = e.spawn(b.ready)
  e.advance(121000)
  H.ok(run.done)
  H.eq(run.values[1], false)
  H.ok(run.values[2]:find('did not take the item', 1, true))
end)

local function fill(S, ...)
  for _, i in ipairs({ ... }) do S.slots['player:' .. i] = { item = 'bread', amount = 1, metadata = {} } end
end

H.test('WHIP inventory: add puts clothes in the first free pocket after the hotbar', function()
  local b, S = inventory()
  fill(S, 1, 2, 4, 5, 6, 7, 9)
  H.ok(b.add(1, piece('a')))
  H.eq(S.log, { { 'give', 'player:8', ITEM, 1, 'purefx_wardrobe' } })
  H.eq(S.slots['player:8'].metadata.uid, 'a')
  H.eq(S.slots['player:3'], nil)
end)

H.test('WHIP inventory: only the hotbar free, the item goes there through AddItem, never on the ground', function()
  local b, S = inventory()
  fill(S, 6, 7, 8, 9)
  H.ok(b.add(1, piece('a')))
  H.eq(S.log, { { 'add', 1, ITEM, 1, true } })
  H.eq(S.slots['player:1'].metadata.uid, 'a')
  S.room = 0
  H.no(b.add(1, piece('b')))
end)

H.test('WHIP inventory: a refused give or an older whip_core falls back to AddItem', function()
  local b, S = inventory()
  S.heavy = true
  H.ok(b.add(1, piece('a')))
  H.eq({ S.log[1][1], S.log[2][1], S.log[2][5] }, { 'give', 'add', true })
  local b2, S2 = inventory()
  S2.oldCore = true
  H.ok(b2.add(1, piece('a')))
  H.eq(S2.log, { { 'add', 1, ITEM, 1, true } })
end)

H.test('WHIP inventory: list, get, take by an address as text', function()
  local b, S = inventory()
  b.add(1, piece('a'))
  b.add(1, piece('b'))
  local list = b.list(1)
  H.eq({ #list, list[2].slot, list[2].piece.uid }, { 2, 'player:7', 'b' })
  H.eq(b.get(1, 'player:7').uid, 'b')
  H.eq(b.take(1, 'player:7', 'b').uid, 'b')
  H.eq(S.slots['player:7'], nil)
end)

H.test('WHIP inventory: a wrong address or uid changes nothing', function()
  local b, S = inventory()
  b.add(1, piece('a'))
  for _, slot in ipairs({ 3, 'player', 'player:', 'player:0', 'container:1', 'player:1:2', 'player:x', {} }) do H.eq(b.get(1, slot), nil) end
  H.eq(b.take(1, 'player:6', 'b'), nil)
  H.ok(S.slots['player:6'])
  S.slots['player:2'] = { item = 'bread', amount = 1, metadata = { uid = 'a' } }
  H.eq(b.get(1, 'player:2'), nil)
end)

H.test('WHIP inventory: using a piece gives its address, and WHIP never eats it itself', function()
  local b, S = inventory()
  local got
  b.onUse(function(src, slot) got = { src, slot } return true end)
  H.eq(S.use[1], ITEM)
  H.eq(S.use[2](4, {}, {}, { kind = 'player', id = 4, sub = 'accessory', slot = 2 }), false)
  H.eq(got, { 4, 'accessory:2' })
end)

H.test('WHIP inventory: carry, commit, and not loaded is nil', function()
  local b, S = inventory()
  H.ok(b.canCarry(1, {}))
  H.ok(b.canCarry(1, { piece('a'), piece('b') }))
  S.room = 1
  H.no(b.canCarry(1, { piece('a'), piece('b') }))
  H.ok(b.commit(1, { 'x' }))
  H.eq(S.ran, { 'x' })
  S.fails = true
  H.no(b.commit(1, { 'x' }))
  S.loaded = false
  H.eq(b.list(1), nil)
end)

H.test('WHIP inventory: after a move the server has to start once more', function()
  local b = inventory()
  H.eq(b.moved(), 'restart')
  H.eq(#b.savedIn(), 5)
  for _, t in ipairs(b.savedIn()) do H.eq({ t.column, t.deep, t.like }, { 'metadata', true, '%"coll"%' }) end
end)

local function ui(side, core, over)
  local e, S = world(side, core, over)
  if side ~= 'client' then e.load('server/guard.lua') end
  return e.Bridge.build('ui', 'whip', side), S, e
end

H.test('WHIP ui server: a call is checked by WHIP and answers', function()
  local cb = {}
  local b, _, e = ui('server', { SecureCallback = function(n, schema, fn) cb[n] = { schema, fn } return true end })
  H.ok(e.Bridge.checkPart('ui', b, 'server'))
  local near = true
  b.register('x', { rate = 500, dead = true, near = function() return near end }, function(src, a, c) return src, a, c end)
  local c = cb['purefx_wardrobe:x']
  H.eq({ c[1].rateLimit, c[1].whileDead, c[1].sheet, #c[1].params }, { 500, true, 'light', 6 })
  H.eq({ c[2](3, {}, 'y', 'z') }, { 3, 'y', 'z' })
  near = false
  H.eq({ c[2](3, {}, 'y') }, { false, 'far' })
  b.register('y', { rate = 200 }, function() end)
  H.eq(cb['purefx_wardrobe:y'][1].whileDead, false)
end)

H.test('WHIP ui server: a notice and a command with named values', function()
  local notes = {}
  local b, S = ui('server', { NotifyPlayer = function(...) notes[#notes + 1] = { ... } return true end })
  b.notify(4, 'error', 'room_limit', 7)
  H.eq(notes[1], { 4, 'You can save 7 outfits. Delete one first.', 'error' })
  local got
  b.command('clothingmenu', { help = 'h', params = { { name = 'id', type = 'number', optional = true } } }, function(src, args) got = { src, args.id } end)
  S.commands.clothingmenu[2](2, { '5' })
  H.eq(got, { 2, '5' })
end)

H.test('WHIP ui client: call, notice, prompt, screen and ped', function()
  local actions, removed, notes, screens = {}, {}, {}, {}
  local b, _, e = ui('client', {
    Callback = function(n, ...) if n == 'purefx_wardrobe:bad' then return false, 'No answer from the server' end if n == 'purefx_wardrobe:full' then return false, 'full' end return n, ... end,
    Notify = function(...) notes[#notes + 1] = { ... } end,
    AddAction = function(d) actions[#actions + 1] = d return d.id, false end,
    RemoveAction = function(id) removed[#removed + 1] = id end,
    SetScreenOpen = function(open) screens[#screens + 1] = open end,
  })
  H.ok(e.Bridge.checkPart('ui', b, 'client'))
  H.eq({ b.call('wear', 1) }, { 'purefx_wardrobe:wear', 1 })
  H.eq({ b.call('bad') }, { false, 'failed' })
  H.eq({ b.call('full') }, { false, 'full' })
  b.notify('error', 'room_limit', 7)
  H.eq(notes[1][2], 'error')
  local used, allowed = 0, true
  local spot = b.spot({ id = 's', coords = H.vec(1, 2, 3), radius = 2.0, label = 'Store', canUse = function() return allowed end, onUse = function() used = used + 1 end })
  local a = actions[1]
  H.eq({ a.id, a.label, a.reach, a.seeFrom, a.at.coords.x }, { 's', 'Store', 2.0, 12.0, 1 })
  H.ok(a.canInteract())
  a.onSelect()
  H.eq(used, 1)
  spot.remove()
  H.eq(removed, { 's' })
  b.spot({ id = 'big', coords = H.vec(1, 2, 3), radius = 60.0, label = 'Store', canUse = function() return true end, onUse = function() end })
  H.eq({ actions[2].reach, actions[2].seeFrom }, { 25.0, 25.0 })
  b.screen(true)
  H.eq(screens, { true })
  local n = 0
  b.onPedChanged(function() n = n + 1 end)
  e.fire('whip_core:appearance:modelChanged', '', {})
  H.eq(n, 1)
end)

H.test('WHIP framework client: contract, load, job and busy', function()
  local dead, cuffed, char = false, false, 7
  local e = world('client', { GetCharId = function() if char then return char end end, IsPlayerDead = function() return dead end,
    GetPlayerJob = function() return { key = 'police', roleLevel = 2, clockedOn = true } end },
    { PlayerPedId = function() return 1 end, IsPedCuffed = function() return cuffed end })
  local b = e.Bridge.build('framework', 'whip', 'client')
  H.ok(e.Bridge.checkPart('framework', b, 'client'))
  local got = {}
  b.onLoaded(function() got[#got + 1] = 'in' end)
  b.onUnloaded(function() got[#got + 1] = 'out' end)
  b.onJob(function(j) got[#got + 1] = j.name end)
  e.fire('whip_core:player:loaded', '', {})
  e.fire('whip_core:job:clockedOn', '', {})
  e.fire('whip_core:job:clockedOff', '', {})
  e.fire('whip_core:player:logout', '', {})
  H.eq(got, { 'in', 'police', 'police', 'out' })
  H.ok(b.isLoaded())
  char = nil
  H.no(b.isLoaded())
  H.eq(b.getJob(), { name = 'police', grade = 2, onDuty = true })
  H.no(b.isBusy())
  dead = true
  H.ok(b.isBusy())
  dead, cuffed = false, true
  H.ok(b.isBusy())
end)

local function creator(core)
  local e, S = world('client', core or {}, { IsNuiFocused = function() return false end, GetRenderingCam = function() return -1 end })
  e.Bridge.ui = { call = function(n, ...) S.asked = { n, ... } return true end }
  return e.Bridge.build('creator', 'whip', 'client'), e, S
end

H.test('WHIP creator: a spawn dresses; the second spawn of a login means the creator closed', function()
  local b, e = creator()
  H.ok(e.Bridge.checkPart('creator', b, 'client'))
  local log = {}
  b.onDone(function() log[#log + 1] = 'done' end)
  b.onApplied(function() log[#log + 1] = 'applied' end)
  e.fire('whip_core:player:spawned', '', {})
  H.eq(log, { 'applied' })
  e.fire('whip_core:player:spawned', '', {})
  H.eq(log, { 'applied', 'applied', 'done' })
  e.fire('whip_core:player:logout', '', {})
  e.fire('whip_core:player:spawned', '', {})
  H.eq(#log, 4)
end)

H.test('WHIP creator: Back opens face and tattoos only, and the server keeps the look', function()
  local got
  local b, e, S = creator({ EditAppearance = function(o) got = o return true end })
  local log = {}
  b.onDone(function() log[#log + 1] = 'done' end)
  H.ok(b.canReopen())
  b.reopen()
  H.eq(got.only, { 'face', 'tattoos' })
  H.ok(b.isOpen())
  H.eq(got.onSave({ look = 1 }), true)
  H.eq(S.asked, { 'creatorLook', { look = 1 } })
  got.onClose(true)
  H.no(b.isOpen())
  H.eq(log, { 'done' })
end)

H.test('WHIP creator: the server keeps a look only while the first outfit is still due', function()
  local kept = {}
  local e = world('server', { SetPlayerAppearance = function(...) kept[#kept + 1] = { ... } return true, {} end })
  local registered = {}
  e.Bridge.onReady = function(fn) e.later = fn end
  e.Bridge.ui = { register = function(n, o, fn) registered[n] = { o, fn } end }
  local due = false
  e.Starter = { needed = function() return due end }
  e.Bridge.build('creator', 'whip', 'server')
  e.later()
  local fn = registered.creatorLook[2]
  H.eq({ fn(3, { a = 1 }) }, { false, 'done' })
  due = true
  H.eq({ fn(3, 'x') }, { false, 'failed' })
  H.eq({ fn(3, { a = 1 }) }, { true })
  H.eq({ kept[1][1], kept[1][3].only }, { 3, { 'face', 'tattoos' } })
end)

H.test('WHIP: whip says who is down', function()
  local b, _, _, _, core = framework({})
  core.IsPlayerDead = function(src) return src == 2 end
  H.no(b.isDown(1))
  H.ok(b.isDown(2))
end)

H.test('WHIP inventory client: our renderer clears the blur WHIP puts behind the inventory, only for the inventory and only when it is ours', function()
  local open, cleared, renderer = true, {}, 'purefx_wardrobe'
  local e = world('client', { IsInventoryOpen = function() return open end }, {
    GetConvar = function(name, d) if name == 'whip_inventory_renderer' then return renderer end return d end,
    TriggerScreenblurFadeOut = function(ms) cleared[#cleared + 1] = ms end })
  e.Bridge.build('inventory', 'whip', 'client')
  e.fire('whip_core:ui:stateChanged', '', { open = true })
  e.advance(1000)
  H.eq(cleared, { 0, 0 })
  open = false
  e.fire('whip_core:ui:stateChanged', '', { open = true })
  e.fire('whip_core:ui:stateChanged', '', { open = false })
  e.advance(1000)
  open, renderer = true, 'whip_core'
  e.fire('whip_core:ui:stateChanged', '', { open = true })
  e.advance(1000)
  H.eq(cleared, { 0, 0 })
end)
