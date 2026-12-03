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

    function impl.spot(def)
      local prompt, inside = L('store_prompt', def.label), false
      local point = lib.points.new({ coords = def.coords.xyz, distance = def.radius })
      function point:onEnter()
        inside = true
        if def.canUse() then lib.showTextUI(prompt) end
      end
      function point:onExit()
        inside = false
        lib.hideTextUI()
      end
      function point:nearby()
        if IsControlJustReleased(0, KEY_E) and def.canUse() then
          lib.hideTextUI()
          def.onUse()
        end
      end
      return { remove = function()
        point:remove()
        if inside then lib.hideTextUI() end
      end }
    end

    impl.blips = Bridge.mapBlips

    function impl.screen() end

    function impl.onPedChanged(fn) lib.onCache('ped', function() fn() end) end

    return impl
  end,
})
