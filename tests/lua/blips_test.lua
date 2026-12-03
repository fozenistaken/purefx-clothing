local H = require('harness')

local function map(default)
  local S = { made = {}, gone = {} }
  local e = H.new({ side = 'client', globals = {
    AddBlipForCoord = function(x) S.made[#S.made + 1] = { x = x } return #S.made end,
    RemoveBlip = function(b) S.gone[#S.gone + 1] = b end,
    SetBlipSprite = function(b, v) S.made[b].sprite = v end,
    SetBlipColour = function(b, v) S.made[b].colour = v end,
    SetBlipScale = function(b, v) S.made[b].scale = v end,
    SetBlipAsShortRange = function() end, BeginTextCommandSetBlipName = function() end, AddTextComponentSubstringPlayerName = function() end, EndTextCommandSetBlipName = function() end,
  } })
  e.Config, e.Bridge = { Blip = default }, {}
  e.load('bridge/ui/common.lua')
  return e, S
end

local DEFAULT = { sprite = 73, colour = 47, scale = 0.7 }
local OWN = { sprite = 1, colour = 2, scale = 0.5 }
local function at(x, look) return { coords = H.vec(x, 0, 0), label = 'l', look = look } end

H.test('blips: the common look, or the own one', function()
  local e, S = map(DEFAULT)
  e.Bridge.mapBlips({ at(1), at(2, OWN) })
  H.eq(S.made, { { x = 1, sprite = 73, colour = 47, scale = 0.7 }, { x = 2, sprite = 1, colour = 2, scale = 0.5 } })
end)

H.test('blips: with none in common only the own ones show', function()
  local e, S = map(false)
  e.Bridge.mapBlips({ at(1), at(2, OWN) })
  H.eq({ #S.made, S.made[1].x }, { 1, 2 })
end)

H.test('blips: drawn again without leaving old ones, also when none are left', function()
  local e, S = map(DEFAULT)
  e.Bridge.mapBlips({ at(1), at(2) })
  e.Config.Blip = false
  e.Bridge.mapBlips({ at(1), at(2) })
  H.eq(S.gone, { 1, 2 })
  e.Bridge.mapBlips({})
  H.eq(#S.gone, 2)
end)

H.test('blips: stores and rooms do not remove each other', function()
  local e, S = map(DEFAULT)
  e.Bridge.mapBlips({ at(1) })
  e.Bridge.mapBlips({ at(2, OWN) }, 'room')
  e.Bridge.mapBlips({ at(3) })
  H.eq({ S.gone, #S.made }, { { 1 }, 3 })
end)
