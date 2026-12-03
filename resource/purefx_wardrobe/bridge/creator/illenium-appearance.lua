local RES = GetCurrentResourceName()
local SAVED = RES .. ':creatorSaved'
local SERVER = 65535

Bridge.define('creator', 'illenium-appearance', {
  version = 'illenium-appearance 5.7.0',

  server = function()
    RegisterNetEvent('illenium-appearance:server:saveAppearance', function()
      local src = source
      if Guard.rate(src, 'creatorSaved', 500) then TriggerClientEvent(SAVED, src) end
    end)
    return {}
  end,

  client = function()
    local onDone, done = Bridge.listeners()
    local onApplied, applied = Bridge.listeners()
    local open = false

    RegisterNetEvent(SAVED, function()
      if source ~= SERVER then return end
      open = false
      applied()
      done()
    end)
    RegisterNetEvent('illenium-appearance:client:reloadSkin', function() applied() end)

    local function parts(names)
      local out = {}
      for _, n in ipairs(names) do out[n] = true end
      return out
    end

    return {
      onDone = onDone,
      onApplied = onApplied,
      isOpen = function() return open end,
      canReopen = function() return true end,
      reopen = function()
        open = true
        exports['illenium-appearance']:startPlayerCustomization(function(appearance)
          open = false
          if appearance then TriggerServerEvent('illenium-appearance:server:saveAppearance', appearance) end
        end, {
          ped = true, headBlend = true, faceFeatures = true, headOverlays = true, tattoos = true, components = false, props = false, enableExit = false,
          componentConfig = parts({ 'masks', 'upperBody', 'lowerBody', 'bags', 'shoes', 'scarfAndChains', 'bodyArmor', 'shirts', 'decals', 'jackets' }),
          propConfig = parts({ 'hats', 'glasses', 'ear', 'watches', 'bracelets' }),
        })
      end,
    }
  end,
})
