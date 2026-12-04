local RES = GetCurrentResourceName()
local SERVER, AGAIN = 65535, 3000

RegisterNetEvent(RES .. ':live', function(kind, id, row)
  if source ~= SERVER then return end
  Bridge.onReady(function()
    Live.put(kind, id, row)
    TriggerEvent(RES .. ':changed', kind, id)
  end)
end)

RegisterNetEvent(RES .. ':liveMany', function(kind, rows)
  if source ~= SERVER or type(rows) ~= 'table' then return end
  Bridge.onReady(function()
    Live.putMany(kind, rows)
    TriggerEvent(RES .. ':changed', kind)
  end)
end)

Bridge.onReady(function()
  CreateThread(function()
    local all = Bridge.ui.call('live')
    while type(all) ~= 'table' do
      Wait(AGAIN)
      all = Bridge.ui.call('live')
    end
    Live.putAll(all)
  end)
end)
