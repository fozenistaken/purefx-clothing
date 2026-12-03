local IMPORT_AGAIN = 30000

Bridge.closed = true

Bridge.onReady(function()
  CreateThread(function()
    local ok, why = Bridge.inventory.ready()
    if not ok then print(('^1[%s] %s^0'):format(GetCurrentResourceName(), why)) end
    DB.ensure()
    if not Remap.run() then return end
    while not Records.import() do Wait(IMPORT_AGAIN) end
    Live.load()
    Prices.load()
    Bridge.closed = false
    for _, src in ipairs(Bridge.framework.players()) do Worn.load(src) end
  end)
end)

Bridge.start()
