local RES = GetCurrentResourceName()
local KEY_E = 38

Bridge.define('ui', 'oxlib', {
  version = 'ox_lib 3.42.2',

  server = function()
    return {
      register = function(name, opts, fn)
        lib.callback.register(('%s:%s'):format(RES, name), function(src, ...)
          if not Guard.rate(src, name, opts.rate) then return false, 'busy' end
          if opts.near and not opts.near(src) then return false, 'far' end
          return fn(src, ...)
        end)
      end,
      notify = function(src, kind, key, ...)
        TriggerClientEvent('ox_lib:notify', src, { type = kind, description = L(key, ...) })
      end,
      command = function(name, opts, fn)
        lib.addCommand(name, { help = opts.help, params = opts.params }, fn)
      end,
    }
  end,

  client = function()
    local impl = {}

    function impl.call(name, ...)
      local res = table.pack(pcall(lib.callback.await, ('%s:%s'):format(RES, name), false, ...))
      if not res[1] then return false, 'failed' end
      return table.unpack(res, 2, res.n)
    end

    function impl.notify(kind, key, ...) lib.notify({ type = kind, description = L(key, ...) }) end

    function impl.clearPrompt() lib.hideTextUI() end

    local radialUse = {}
    AddEventHandler(RES .. ':radial', function(d)
      local use = type(d) == 'table' and radialUse[d.id]
      if use then use() end
    end)

    local function target()
      if Config.Interact ~= 'auto' then return nil end
      if GetResourceState('ox_target') == 'started' then return 'ox_target' end
      if GetResourceState('qb-target') == 'started' then return 'qb-target' end
    end

    local function targetSpot(def, how)
      local name, icon = RES .. ':' .. def.id, 'fa-solid fa-' .. (def.icon or 'shirt')
      local function can() return def.canUse() == true end
      if how == 'ox_target' then
        local id = exports.ox_target:addSphereZone({ coords = def.coords.xyz, radius = def.radius,
          options = { { name = name, label = def.label, icon = icon, canInteract = can, onSelect = function() def.onUse() end } } })
        return { remove = function() exports.ox_target:removeZone(id) end }
      end
      exports['qb-target']:AddCircleZone(name, def.coords.xyz, def.radius, { name = name, useZ = true, debugPoly = false },
        { options = { { label = def.label, icon = icon, canInteract = can, action = function() def.onUse() end } }, distance = def.radius })
      return { remove = function() exports['qb-target']:RemoveZone(name) end }
    end

    local function radial(def, on)
      if not Config.Radial then return end
      local id = RES .. ':' .. def.id
      if lib.addRadialItem then
        if on then lib.addRadialItem({ id = id, icon = def.icon or 'shirt', label = def.label, onSelect = function() def.onUse() end }) else lib.removeRadialItem(id) end
      elseif GetResourceState('qb-radialmenu') == 'started' then
        radialUse[id] = on and def.onUse or nil
        if on then exports['qb-radialmenu']:AddOption({ id = id, title = def.label, icon = def.icon or 'shirt', type = 'client', event = RES .. ':radial', shouldClose = true }, id)
        else exports['qb-radialmenu']:RemoveOption(id) end
      end
    end

    function impl.spot(def)
      local how = target()
      if how then return targetSpot(def, how) end
      local prompt, inside = L('store_prompt', def.label), false
      local point = lib.points.new({ coords = def.coords.xyz, distance = def.radius })
      function point:onEnter()
        inside = true
        if def.canUse() then
          lib.showTextUI(prompt)
          radial(def, true)
        end
      end
      function point:onExit()
        inside = false
        lib.hideTextUI()
        radial(def, false)
      end
      function point:nearby()
        if IsControlJustReleased(0, KEY_E) and def.canUse() then
          lib.hideTextUI()
          def.onUse()
        end
      end
      return { remove = function()
        point:remove()
        if inside then
          lib.hideTextUI()
          radial(def, false)
        end
      end }
    end

    impl.blips = Bridge.mapBlips

    function impl.screen() end

    function impl.onPedChanged(fn) lib.onCache('ped', function() fn() end) end

    return impl
  end,
})
