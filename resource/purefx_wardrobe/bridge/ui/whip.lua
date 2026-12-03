local RES = GetCurrentResourceName()
local VALUES = { { 'a', 'any' }, { 'b', 'any' }, { 'c', 'any' }, { 'd', 'any' }, { 'e', 'any' }, { 'f', 'any' } }
local MAX_REACH, SEE_PAST = 25.0, 10.0
local REASONS = { ['Rate limited'] = 'busy', ['Too far away'] = 'far' }

local function answer(ok, why, ...)
  if ok == false and type(why) == 'string' and not why:match('^[%l_]+$') then return false, REASONS[why] or 'failed' end
  return ok, why, ...
end

Bridge.define('ui', 'whip', {
  version = 'whip_core 1.6.0',

  server = function()
    return {
      register = function(name, opts, fn)
        Whip.register(function()
          Whip.core:SecureCallback(('%s:%s'):format(RES, name), { rateLimit = opts.rate, whileDead = opts.dead == true, sheet = 'light', params = VALUES },
            function(src, _, ...)
              if opts.near and not opts.near(src) then return false, 'far' end
              return fn(src, ...)
            end)
        end)
      end,
      notify = function(src, kind, key, ...) Whip.core:NotifyPlayer(src, L(key, ...), kind) end,
      command = function(name, opts, fn)
        Whip.command(name, {}, function(src, args)
          local named = {}
          for i, p in ipairs(opts.params or {}) do named[p.name] = args[i] end
          fn(src, named)
        end)
      end,
    }
  end,

  client = function()
    local impl = {}

    function impl.call(name, ...) return answer(Whip.core:Callback(('%s:%s'):format(RES, name), ...)) end

    function impl.notify(kind, key, ...) Whip.core:Notify(L(key, ...), kind) end

    function impl.clearPrompt() end

    function impl.spot(def)
      local reach = math.min(def.radius, MAX_REACH)
      Whip.register(function()
        Whip.core:AddAction({
          id = def.id, at = { coords = def.coords.xyz }, label = def.label, focusMode = 'near',
          reach = reach, seeFrom = math.min(reach + SEE_PAST, MAX_REACH),
          canInteract = function() return def.canUse() end,
          onSelect = function() def.onUse() end,
        })
      end)
      return { remove = function() Whip.core:RemoveAction(def.id) end }
    end

    impl.blips = Bridge.mapBlips

    function impl.screen(open) Whip.core:SetScreenOpen(open) end

    function impl.onPedChanged(fn)
      AddEventHandler('whip_core:appearance:modelChanged', function() fn() end)
    end

    return impl
  end,
})
