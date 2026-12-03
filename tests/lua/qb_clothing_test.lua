local H = require('harness')

local function load(exports)
  local e = H.new({ side = 'client', exports = { ['qb-clothing'] = exports or {} } })
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/creator/qb-clothing.lua')
  return e.Bridge.build('creator', 'qb-clothing', 'client'), e
end

H.test('qb-clothing: the client has the whole contract', function()
  local b, e = load()
  H.ok(e.Bridge.checkPart('creator', b, 'client'))
end)

H.test('qb-clothing: a closed menu means dress again and done', function()
  local b, e = load()
  local log = {}
  b.onDone(function() log[#log + 1] = 'done' end)
  b.onApplied(function() log[#log + 1] = 'applied' end)
  e.fire('qb-clothing:client:onMenuClose', '')
  H.eq(log, { 'applied', 'done' })
end)

H.test('qb-clothing: a loaded look dresses again, but a look put on another ped does not', function()
  local b, e = load()
  e.PlayerPedId = function() return 5 end
  local n = 0
  b.onApplied(function() n = n + 1 end)
  e.fire('qb-clothing:client:loadPlayerClothing', '', {}, 5)
  e.fire('qb-clothing:client:loadPlayerClothing', '', {})
  e.fire('qb-clothing:client:loadPlayerClothing', '', {}, 99)
  H.eq(n, 2)
end)

H.test('qb-clothing: open is asked, there is no Back, and the tabs stay', function()
  local open = true
  local b = load({ IsCreatingCharacter = function() return open end })
  H.ok(b.isOpen())
  open = false
  H.no(b.isOpen())
  H.no(b.canReopen())
end)
