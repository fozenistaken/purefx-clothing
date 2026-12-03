local MAX_KEYS, MAX_PRICE = 10000, 10000000
local saved = {}

Prices = {}

local function sales()
  local out, now = {}, os.time()
  for cat, x in pairs(Live.all('sale')) do
    if not x.ends or x.ends > now then out[cat] = x.percent end
  end
  return out
end

function Prices.of(g, cat, coll, li, tex)
  local list = sales()
  local percent = math.max(list.all or 0, list[cat] or 0)
  return math.floor(Pieces.priceOf(g, cat, coll, li, tex, saved) * (100 - percent) / 100 + 0.5)
end

function Prices.set(keys, price)
  if type(keys) ~= 'table' or #keys > MAX_KEYS then return false, 'value' end
  if price ~= nil then
    price = Pieces.whole(price, 0, MAX_PRICE)
    if not price then return false, 'value' end
  end
  local good = {}
  for _, k in ipairs(keys) do
    if Pieces.validPriceKey(k) then good[#good + 1] = k end
  end
  if #good == 0 then return false, 'value' end
  DB.setPrices(good, price)
  for _, k in ipairs(good) do saved[k] = price end
  Live.tell('price', #good == 1 and good[1] or nil)
  return true
end

Bridge.onReady(function()
  Bridge.ui.register('prices', { rate = 1000, dead = true }, function(src)
    return { prices = saved, list = Pieces.listPrices(Worn.genderOf(src)), default = Config.DefaultPrice, sale = sales(), admin = Bridge.framework.isAdmin(src) }
  end)

  Bridge.ui.register('setPrices', { rate = 200 }, function(src, keys, price)
    return Api.call('setPrices', { by = src }, keys, price)
  end)
end)

function Prices.all() return saved end

function Prices.load() saved = DB.prices() end

exports('priceOf', Prices.of)
