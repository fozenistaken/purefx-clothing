local RES = GetCurrentResourceName()
local REACH = 4.0
local STEPS = {
  barber = { 'hair', hair = true, details = true },
  surgeon = { 'face', face = true },
  tattoo = { 'tattoos', tattoos = true },
}

Shops = {}

local catalogue

local function placeNear(src, kind)
  if not STEPS[kind] then return nil end
  local pos = GetEntityCoords(GetPlayerPed(src))
  for _, s in ipairs(Live.shops(kind)) do
    if #(pos - s.coords.xyz) <= s.radius + REACH then return s end
  end
end

function Shops.prices(kind, place)
  local out = {}
  for _, key in ipairs(Look.priceKeys(kind)) do
    out[key] = place.prices and place.prices[key] or Config.Shops[kind].prices[key] or 0
  end
  return out
end

local function tattooList()
  if catalogue then return catalogue end
  catalogue = {}
  local ok, d = pcall(json.decode, LoadResourceFile(RES, 'data/tattoos.json') or '')
  for _, t in ipairs(ok and type(d) == 'table' and type(d.tattoos) == 'table' and d.tattoos or {}) do
    if t.type == 'tattoo' and type(t.collection) == 'string' and type(t.name) == 'string' then catalogue[Look.tattooKey(t)] = t end
  end
  return catalogue
end

local function bodyOf(src) return GetEntityModel(GetPlayerPed(src)) == `mp_f_freemode_01` and 'f' or 'm' end

function Shops.fadeOk(src, fade)
  if not fade then return true end
  local t = tattooList()[Look.tattooKey(fade)]
  return t ~= nil and Look.isFade(t) and (t.gender == '' or t.gender == bodyOf(src))
end

local function tattooCost(src, prices, from, to)
  local now, had, list, g, total = {}, {}, tattooList(), bodyOf(src), 0
  if #to.tattoos > Config.Shops.tattoo.max and #to.tattoos > #from.tattoos then return nil, 'tattoo_max' end
  for _, t in ipairs(from.tattoos) do had[Look.tattooKey(t)] = true end
  for _, t in ipairs(to.tattoos) do
    local key, known = Look.tattooKey(t), list[Look.tattooKey(t)]
    now[key] = true
    if not had[key] then
      if not known or not known.label or (known.gender ~= '' and known.gender ~= g) then return nil, 'tattoo' end
      total = total + math.floor((tonumber(known.cost) or 0) * prices.percent / 100 + 0.5)
    end
    if known then t.zone = known.zone end
  end
  for _, t in ipairs(from.tattoos) do
    if not now[Look.tattooKey(t)] then total = total + prices.remove end
  end
  return total
end

local function quote(src, kind, place, from, to)
  local prices, list = Shops.prices(kind, place), Look.changed(kind, from, to)
  if kind == 'tattoo' then
    from.tattoos, to.tattoos = from.tattoos or {}, to.tattoos or {}
    local total, why = tattooCost(src, prices, from, to)
    return list, total, why
  end
  if not Shops.fadeOk(src, to.fade) then return list, nil, 'fade' end
  local total = 0
  for _, key in ipairs(list) do total = total + prices[key] end
  return list, total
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
  local saved = Looks.get(src)
  if not saved then return false, 'failed' end
  return { draft = Drafts.get(src, kind, STEPS[kind]) or false, prices = Shops.prices(kind, place), pay = Config.PayWith,
    tattoos = kind == 'tattoo' and (saved.tattoos or {}) or nil, max = kind == 'tattoo' and Config.Shops.tattoo.max or nil }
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
  local list, total, why = quote(src, kind, place, from, to)
  if not total then return false, why end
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
