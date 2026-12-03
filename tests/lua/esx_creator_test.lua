local H = require('harness')

local function load(name, side, answers)
  local S = { focus = false, cam = -1, faded = false, calls = {}, registered = {} }
  local e = H.new({ side = side, exports = { esx_skin = { GetSkin = function(src) S.asked = src return S.skin, S.ok ~= false end } },
    globals = { IsNuiFocused = function() return S.focus end, GetRenderingCam = function() return S.cam end } })
  e.load('shared/bridge.lua')
  e.load('bridge/framework/common.lua')
  e.load('bridge/creator/' .. name .. '.lua')
  local ready
  e.Bridge.onReady = function(fn) ready = fn end
  e.Bridge.ui = {
    call = function(n) S.calls[#S.calls + 1] = n return answers and answers[n] end,
    register = function(n, opts, fn) S.registered[n] = { opts, fn } end,
  }
  local b = e.Bridge.build('creator', name, side)
  if ready then ready() end
  return b, e, S
end

local function count(b)
  local log = {}
  b.onDone(function() log[#log + 1] = 'done' end)
  b.onApplied(function() log[#log + 1] = 'applied' end)
  return log
end

for _, name in ipairs({ 'fivem-appearance', 'esx_skin' }) do
  H.test(name .. ': the client has the whole contract, no Back, and the tabs stay', function()
    local b, e = load(name, 'client')
    H.ok(e.Bridge.checkPart('creator', b, 'client'))
    H.no(b.canReopen())
  end)

  H.test(name .. ': open means the mouse is taken and a script camera shows', function()
    local b, _, S = load(name, 'client')
    H.no(b.isOpen())
    S.focus = true
    H.no(b.isOpen())
    S.cam = 4
    H.ok(b.isOpen())
  end)

  H.test(name .. ': a phone or another menu without a camera is not the creator', function()
    local b, e, S = load(name, 'client', { creatorSaved = true })
    local log = count(b)
    S.focus = true
    e.advance(3000)
    S.focus = false
    e.advance(5000)
    H.eq(log, {})
  end)
end

H.test('fivem-appearance: closed for a moment means dress again and done', function()
  local b, e, S = load('fivem-appearance', 'client')
  local log = count(b)
  S.focus, S.cam = true, 4
  e.advance(3000)
  S.focus, S.cam = false, -1
  e.advance(400)
  H.eq(log, {})
  e.advance(3000)
  H.eq(log, { 'applied', 'done' })
  e.advance(20000)
  H.eq(#log, 2)
end)

H.test('fivem-appearance: a step that closes and opens the next one is not done yet', function()
  local b, e, S = load('fivem-appearance', 'client')
  local log = count(b)
  S.focus, S.cam = true, 4
  e.advance(2000)
  S.focus, S.cam = false, -1
  e.advance(800)
  S.focus, S.cam = true, 4
  e.advance(5000)
  H.eq(log, {})
  S.focus, S.cam = false, -1
  e.advance(4000)
  H.eq(log, { 'applied', 'done' })
end)

H.test('esx_skin: a loaded model dresses again', function()
  local b, e = load('esx_skin', 'client')
  local log = count(b)
  e.fire('skinchanger:modelLoaded', '')
  H.eq(log, { 'applied' })
end)

H.test('esx_skin: closed and saved is done, closed without saving is not', function()
  local answers = { creatorSaved = false }
  local b, e, S = load('esx_skin', 'client', answers)
  local log = count(b)
  local function openAndClose()
    S.focus, S.cam = true, 4
    e.advance(2000)
    S.focus, S.cam = false, -1
    e.advance(4000)
  end
  openAndClose()
  H.eq(log, { 'applied' })
  answers.creatorSaved = true
  openAndClose()
  H.eq(log, { 'applied', 'applied', 'done' })
  H.eq(S.calls, { 'creatorSaved', 'creatorSaved' })
end)

H.test('esx_skin: the server answers from the saved skin', function()
  local _, _, S = load('esx_skin', 'server')
  local ask = S.registered.creatorSaved
  H.ok(ask[1].rate)
  S.skin = nil
  H.eq(ask[2](7), false)
  H.eq(S.asked, 7)
  S.skin = { sex = 0 }
  H.eq(ask[2](7), true)
  S.ok = false
  H.eq(ask[2](7), false)
end)
