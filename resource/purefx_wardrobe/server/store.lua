local RES = GetCurrentResourceName()
local REACH = 4.0

Store = {}

local granted, allowed = {}, {}

local function nearStore(src)
  local pos = GetEntityCoords(GetPlayerPed(src))
  for _, s in ipairs(Live.stores()) do
    if #(pos - s.coords.xyz) <= s.radius + REACH then return true end
  end
  return false
end

function Store.grant(src) granted[src] = GetGameTimer() + Config.AdminMenu.minutes * 60000 end

function Store.allow(src, minutes) allowed[src] = GetGameTimer() + minutes * 60000 end

function Store.mayOpen(src) return (allowed[src] or 0) >= GetGameTimer() or nearStore(src) end

local function hasGift(src) return (granted[src] or 0) >= GetGameTimer() end

local function accountAllowed(account)
  for _, a in ipairs(Config.PayWith) do
    if a == account then return true end
  end
  return false
end

function Store.mint(piece)
  piece.uid, piece.stamp = Pieces.newUid(), Records.stamp()
  return piece
end

local function readBasket(src, basket, gift)
  if type(basket) ~= 'table' or #basket == 0 or #basket > Config.MaxBasket then return nil end
  local g, pieces, total = Worn.genderOf(src), {}, 0
  for i = 1, #basket do
    local b = basket[i]
    local piece = Pieces.clean(g, b)
    if not piece or Pieces.now(piece) ~= piece or Pieces.CAT[b.cat].off or not (gift or Pieces.forSale(piece)) then return nil end
    local price = Prices.of(g, b.cat, piece.coll, piece.li, piece.tex)
    pieces[i] = { piece = piece, price = price }
    total = total + price
  end
  return pieces, total
end

local function buy(src, basket, account, wearNow, gift)
  local charId = Bridge.framework.getCharId(src)
  if not charId then return false, 'failed' end
  if not gift and not Store.mayOpen(src) then return false, 'far' end
  local pieces, total = readBasket(src, basket, gift)
  if not pieces then return false, 'basket' end
  if gift then total = 0 end
  local list = {}
  for i, x in ipairs(pieces) do list[i] = x.piece end
  if not Guard.before('buy', src, { pieces = list, total = total, account = account, wearNow = wearNow, gift = gift }) then return false, 'cancelled' end
  if not wearNow then
    if not Bridge.inventory.canCarry(src, list) then return false, 'full' end
  end

  local receipt
  if not gift and not accountAllowed(account) then return false, 'money' end
  if total > 0 then
    receipt = Bridge.framework.charge(src, account, total, RES)
    if not receipt then return false, 'money' end
  end

  local function here() return Bridge.framework.isCurrent(src, charId) end
  local given, back, left = 0, 0, {}
  for _, piece in ipairs(list) do Store.mint(piece) end
  local saved = Records.save(list)
  for _, x in ipairs(pieces) do
    local piece, ok = x.piece, saved and here()
    if ok then
      if wearNow then ok = Worn.wearNew(src, piece) else ok = Bridge.inventory.add(src, piece) end
    end
    if ok then given = given + 1 else left[#left + 1] = x end
  end
  if here() then
    for _, x in ipairs(left) do back = back + x.price end
    if receipt and back > 0 then Bridge.framework.refund(receipt, back) end
    local undone = {}
    for i, x in ipairs(left) do undone[i] = x.piece end
    if saved then Records.drop(undone) end
  else
    for _, x in ipairs(left) do
      if Worn.park(charId, x.piece) then given = given + 1 end
    end
  end
  if wearNow then Worn.push(src) end
  if given == 0 then return false, saved and 'full' or 'failed' end
  local paid = gift and 0 or total - back
  Guard.after('buy', src, { pieces = list, total = paid, account = account, wearNow = wearNow, gift = gift })
  return true, paid
end

Bridge.onReady(function()
  Bridge.ui.register('buy', { rate = 500 }, function(src, basket, account, wearNow, gift)
    gift = gift == true and hasGift(src)
    local ok, done, what = Guard.lock(src, function() return buy(src, basket, account, wearNow == true, gift) end)
    if not ok then return false, done end
    return done, what
  end)

  Bridge.ui.register('giftDone', { rate = 200, dead = true }, function(src)
    granted[src] = nil
    return true
  end)

  Bridge.framework.onUnloaded(function(src) granted[src], allowed[src] = nil, nil end)
end)
