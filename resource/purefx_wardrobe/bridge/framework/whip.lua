local function jobOf(j)
  return j and { name = j.key, grade = j.roleLevel or 0, onDuty = j.clockedOn == true } or nil
end

Bridge.define('framework', 'whip', {
  version = 'whip_core 1.6.0',

  server = function()
    local chars = Bridge.characters()
    local impl = chars.fill({})

    local admin = GetCurrentResourceName() .. '_admin'
    Whip.register(function() Whip.core:RegisterPermission(admin, { label = L('admin_permission') }) end)
    impl.isAdmin = function(src) return Whip.core:HasPermission(src, admin) == true end

    local function seed()
      for src, p in pairs(Whip.core:GetPlayers({ light = true }) or {}) do
        if not impl.getCharId(src) then chars.known(src, p.charId) end
      end
    end

    impl.ensureTable = function(name, sql)
      local ok, why = Whip.core:EnsureTable(name, sql)
      if ok then seed() end
      return ok, why
    end

    impl.getName = function(src)
      local p = Whip.core:GetPlayer(src)
      return p and p.fullName or ''
    end
    impl.getJob = function(src)
      local on = jobOf(Whip.core:GetPlayerJob(src))
      if on then return on end
      local _, first = next(Whip.core:GetPlayerJobs(src) or {})
      return jobOf(first)
    end
    impl.hasJob = function(src, name, minGrade, onDutyOnly)
      for _, j in pairs(Whip.core:GetPlayerJobs(src) or {}) do
        if Bridge.jobFits(jobOf(j), name, minGrade, onDutyOnly) then return true end
      end
      return false
    end
    impl.isDown = function(src) return Whip.core:IsPlayerDead(src) == true end
    impl.getMoney = function(src, account)
      if account == 'cash' then return Whip.core:GetPlayerCash(src) or 0 end
      return Whip.core:GetBalance(src) or 0
    end
    impl.charge = function(src, account, amount, reason)
      local receipt = Whip.core:ChargePlayer(src, amount, { method = account, reason = reason })
      return receipt and { receipt = receipt, amount = amount }
    end
    impl.refund = function(r, amount) return Whip.core:RefundPlayer(r.receipt, amount or r.amount) == true end

    AddEventHandler('whip_core:player:loaded', function(e)
      if not e.phantom then chars.enter(e.source, e.charId) end
    end)
    AddEventHandler('whip_core:player:logout', function(e) chars.leave(e.source) end)
    return impl
  end,

  client = function()
    local onLoaded, loaded = Bridge.listeners()
    local onUnloaded, unloaded = Bridge.listeners()
    local onJob, jobChanged = Bridge.listeners()
    local function job() return jobOf(Whip.core:GetPlayerJob()) end
    AddEventHandler('whip_core:player:loaded', function() loaded() end)
    AddEventHandler('whip_core:player:logout', function() unloaded() end)
    AddEventHandler('whip_core:job:clockedOn', function() jobChanged(job()) end)
    AddEventHandler('whip_core:job:clockedOff', function() jobChanged(job()) end)
    return {
      isLoaded = function()
        local id = Whip.core:GetCharId()
        return type(id) == 'number'
      end,
      onLoaded = onLoaded,
      onUnloaded = onUnloaded,
      onJob = onJob,
      getJob = job,
      isBusy = function() return Whip.core:IsPlayerDead() == true or IsPedCuffed(PlayerPedId()) end,
    }
  end,
})
