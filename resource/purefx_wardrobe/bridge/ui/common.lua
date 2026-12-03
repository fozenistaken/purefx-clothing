local shown = {}

local function mark(b, look)
  local blip = AddBlipForCoord(b.coords.x, b.coords.y, b.coords.z)
  SetBlipSprite(blip, look.sprite)
  SetBlipColour(blip, look.colour)
  SetBlipScale(blip, look.scale)
  SetBlipAsShortRange(blip, true)
  BeginTextCommandSetBlipName('STRING')
  AddTextComponentSubstringPlayerName(b.label)
  EndTextCommandSetBlipName(blip)
  return blip
end

function Bridge.mapBlips(list, group)
  group = group or 'store'
  for _, blip in ipairs(shown[group] or {}) do RemoveBlip(blip) end
  local now = {}
  for _, b in ipairs(list) do
    local look = b.look or Config.Blip
    if look then now[#now + 1] = mark(b, look) end
  end
  shown[group] = now
end
