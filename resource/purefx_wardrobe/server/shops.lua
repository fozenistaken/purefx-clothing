local RES = GetCurrentResourceName()
local REACH = 4.0
local STEPS = {
  barber = { 'hair', hair = true, details = true },
  surgeon = { 'face', face = true },
}

Shops = {}

local function placeNear(src, kind)
  if not STEPS[kind] then return nil end
  local pos = GetEntityCoords(GetPlayerPed(src))
  for _, s in ipairs(Live.shops(kind)) do
    if #(pos - s.coords.xyz) <= s.radius + REACH then return s end
  end
end

function Shops.prices(kind, place)
  local out = {}
  for _, s in ipairs(Look.SHOPS[kind]) do
    out[s.key] = place.prices and place.prices[s.key] or Config.Shops[kind].prices[s.key] or 0
  end
  return out
end

local function accountAllowed(account)
  for _, a in ipairs(Config.PayWith) do
    if a == account then return true end
  end
  return false
end

local function open(src, kind)
  local place = placeNear(src, kind)
  if not place then return false, 'far' end
  if not Looks.get(src) then return false, 'failed' end
  return { draft = Drafts.get(src, kind, STEPS[kind]) or false, prices = Shops.prices(kind, place), pay = Config.PayWith }
end

local function keep(src, kind, head, step)
  if not placeNear(src, kind) then return false, 'far' end
  if head == false then return Drafts.drop(src, kind) end
  return Drafts.keep(src, kind, head, step, STEPS[kind])
end

local function pay(src, kind, head, account)
  local charId = Bridge.framework.getCharId(src)
  local place = placeNear(src, kind)
  if not charId or not place then return false, 'far' end
  local to, from = Look.clean(head), Looks.get(src)
  if not to or not from then return false, 'failed' end
  local prices, total, list = Shops.prices(kind, place), 0, Look.changed(kind, from, to)
  for _, key in ipairs(list) do total = total + prices[key] end
  if #list == 0 then
    Drafts.drop(src, kind)
    return true, 0
  end
  if not accountAllowed(account) then return false, 'money' end
  local data = { kind = kind, services = list, total = total, account = account }
  if not Guard.before('shop', src, data) then return false, 'cancelled' end
  local receipt
  if total > 0 then
    receipt = Bridge.framework.charge(src, account, total, RES)
    if not receipt then return false, 'money' end
  end
  local saved = Bridge.framework.isCurrent(src, charId) and Looks.put(src, Look.take(kind, from, to), kind)
  if not saved then
    if receipt then Bridge.framework.refund(receipt, total) end
    return false, 'failed'
  end
  Drafts.drop(src, kind)
  Guard.after('shop', src, data)
  return true, total
end

Bridge.onReady(function()
  Bridge.ui.register('shopOpen', { rate = 1000 }, open)
  Bridge.ui.register('shopDraft', { rate = 500 }, Guard.locked(keep))
  Bridge.ui.register('shopPay', { rate = 1000 }, Guard.locked(pay))
end)
