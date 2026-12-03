local H = require('harness')

local function load(side, exports)
  local e = H.new({ side = side, exports = exports })
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  if side ~= 'client' then e.load('server/guard.lua') end
  e.load('bridge/creator/illenium-appearance.lua')
  return e.Bridge.build('creator', 'illenium-appearance', side or 'server'), e
end

H.test('illenium: the client has the whole contract', function()
  local b, e = load('client')
  H.ok(e.Bridge.checkPart('creator', b, 'client'))
end)

H.test('illenium: a saved look is told to that player, not more than twice a second', function()
  local _, e = load()
  e.fire('illenium-appearance:server:saveAppearance', 7, { model = 'x' })
  e.fire('illenium-appearance:server:saveAppearance', 7, { model = 'x' })
  H.eq(#e.sent, 1)
  H.eq({ e.sent[1].name, e.sent[1].src, #e.sent[1].args }, { 'purefx_wardrobe:creatorSaved', 7, 0 })
end)

H.test('illenium: saved means done and dress again, only from the server', function()
  local b, e = load('client')
  local log = {}
  b.onDone(function() log[#log + 1] = 'done' end)
  b.onApplied(function() log[#log + 1] = 'applied' end)
  e.fire('purefx_wardrobe:creatorSaved', '')
  H.eq(log, {})
  e.fire('purefx_wardrobe:creatorSaved', 65535)
  H.eq(log, { 'applied', 'done' })
  e.fire('illenium-appearance:client:reloadSkin', 65535)
  H.eq(log[3], 'applied')
end)

H.test('illenium: Back opens it without clothing tabs and saves on submit', function()
  local got
  local b, e = load('client', { ['illenium-appearance'] = { startPlayerCustomization = function(cb, config) got = { cb, config } end } })
  H.ok(b.canReopen())
  b.reopen()
  H.ok(b.isOpen())
  H.eq({ got[2].components, got[2].props, got[2].enableExit, got[2].headBlend }, { false, false, false, true })
  got[1]({ model = 'm' })
  H.no(b.isOpen())
  H.eq(e.toServer[1].name, 'illenium-appearance:server:saveAppearance')
  b.reopen()
  got[1](nil)
  H.eq(#e.toServer, 1)
end)
