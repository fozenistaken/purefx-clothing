local RES = GetCurrentResourceName()

Menu = { mode = nil, ready = false, admin = false }

local jobPieces
local lookAtOpen, armAtOpen

local STRIP = {
  top = { [11] = { m = 15, f = 15 }, [8] = 'none', [3] = { m = 15, f = 15 }, [9] = { m = 0, f = 0 }, [10] = { m = 0, f = 0 } },
  legs = { [4] = { m = 61, f = 17 } },
  shoes = { [6] = { m = 34, f = 35 } },
}
local stripped = {}

local function stripState()
  local s = {}
  for part in pairs(STRIP) do s[part] = stripped[part] ~= nil end
  return s
end

local function strip(p, part, on)
  local g = Ped.gender(p)
  if on and not stripped[part] and g then
    local keep = {}
    for comp, bare in pairs(STRIP[part]) do
      keep[comp] = { Ped.getComp(p, comp) }
      Ped.setComp(p, comp, '', bare == 'none' and Config.NoUndershirt[g] or bare[g], 0)
    end
    stripped[part] = keep
  elseif not on and stripped[part] then
    for comp, v in pairs(stripped[part]) do Ped.setComp(p, comp, v[1], v[2], v[3]) end
    stripped[part] = nil
  end
end

local function stripForget(comp)
  for part, keep in pairs(stripped) do
    if keep[comp] then
      keep[comp] = nil
      if comp == 11 then keep[8], keep[3] = nil, nil end
      if next(keep) == nil then stripped[part] = nil end
    end
  end
end

local function stripBack(p)
  for part in pairs(STRIP) do strip(p, part, false) end
end

local function matchState()
  local s = Match.state
  return { shirt = s.shirt, shirtTex = s.shirtTex, arm = s.arm }
end

local function categories(room)
  local list = {}
  for _, c in ipairs(Config.Categories) do
    if not c.off and (room or not c.locker) then
      local slot = Pieces.SLOT[Pieces.slotOf(c.key)]
      list[#list + 1] = { key = c.key, label = c.label, one = slot and slot.label, cam = c.cam, prefix = c.prefix, prop = c.prop ~= nil, part = Pieces.partOf(c), keep = c.keep == true }
    end
  end
  return list
end

local function sameLook(a, b)
  for part, v in pairs(a) do
    local w = b[part]
    if v[1] ~= w[1] or v[2] ~= w[2] or v[3] ~= w[3] then return false end
  end
  return true
end

local function packLabels(p)
  local out = {}
  for i = 0, GetPedCollectionsCount(p) - 1 do
    local name = GetPedCollectionName(p, i) or ''
    local label = Pieces.packLabel(name)
    if name ~= '' and label ~= name then out[name:lower()] = label end
  end
  return out
end

function Menu.isOpen() return Menu.mode ~= nil end

function Menu.taken() return Menu.mode ~= nil or (Creator ~= nil and Creator.open) end

function Menu.roomIsCivil() lookAtOpen, armAtOpen = Ped.look(), Match.state.arm end

function Menu.open(mode, opts)
  opts = opts or {}
  local p = PlayerPedId()
  local g = Ped.gender(p)
  if Menu.taken() or not Menu.ready then return false end
  if not g then
    Bridge.ui.notify('error', 'only_freemode')
    return false
  end
  if mode ~= 'starter' and Bridge.framework.isBusy() then
    Bridge.ui.notify('error', 'not_now')
    return false
  end
  if Screen then Screen.close() end
  if TryOn then TryOn.stop() end
  Menu.mode = mode
  local info = Bridge.ui.call('prices')
  if type(info) ~= 'table' then
    Menu.mode = nil
    return false
  end
  Menu.admin = info.admin == true and mode ~= 'starter'
  local shop = (mode == 'store' or mode == 'gift') and Pieces.option('store') or nil
  local money = shop and Bridge.ui.call('pack')
  if Menu.mode ~= mode then return false end
  local room = mode == 'room'
  jobPieces = room and Pieces.jobPieces(g, opts.room.groups) or nil
  lookAtOpen, armAtOpen = Ped.look(), Match.state.arm
  if room then Match.state.arm = 'manual' end
  Dress.hold(true)
  Bridge.ui.clearPrompt()
  Bridge.ui.screen(true)
  SetNuiFocus(true, true)
  Camera.on(opts.fromView)
  FreezeEntityPosition(p, true)
  ClearPedTasks(p)
  stripped = {}
  local store = {
    prices = info.prices, list = info.list, default = info.default, sale = info.sale or {}, names = Pieces.liveNames(g), admin = Menu.admin, pay = Config.PayWith, max = Config.MaxBasket,
    starter = mode == 'starter', gift = mode == 'gift', required = opts.required or {}, keep = opts.keep, back = opts.back,
  }
  if type(money) == 'table' then store.cash, store.bank = money.cash, money.bank end
  if room then store.locker = { outfits = opts.room.outfits, max = opts.room.max, presets = opts.room.presets } end
  SendNUIMessage({ action = 'open', shop = shop, gender = g, cats = categories(room), state = matchState(), pictures = Config.Pictures, texts = Texts, lang = Config.Locale,
    labels = { custom = Config.CustomLabel or L('ui_custom'), packs = packLabels(p) }, store = store })
  return true
end

function Menu.hide(keepCamera)
  Menu.mode, Menu.admin = nil, false
  SetNuiFocus(false, false)
  Bridge.ui.screen(false)
  SendNUIMessage({ action = 'close' })
  FreezeEntityPosition(PlayerPedId(), false)
  if not keepCamera then Camera.off() end
  Dress.hold(false)
end

function Menu.close()
  local room = Menu.mode == 'room'
  if room then stripBack(PlayerPedId()) else stripped = {} end
  jobPieces = nil
  Menu.hide()
  if not room then
    Match.state.arm = armAtOpen
    Dress.again()
    return
  end
  local look = Ped.look()
  if sameLook(look, lookAtOpen) then
    Match.state.arm = armAtOpen
  else
    Dress.uniform(look)
  end
end

local function pieceCount(p, cat, name)
  return cat.prop and GetNumberOfPedCollectionPropDrawableVariations(p, cat.prop, name) or GetNumberOfPedCollectionDrawableVariations(p, cat.comp, name)
end

local function texCount(p, cat, coll, li)
  if li == nil or li < 0 then return 0 end
  if cat.prop then return GetNumberOfPedCollectionPropTextureVariations(p, cat.prop, coll, li) end
  return GetNumberOfPedCollectionTextureVariations(p, cat.comp, coll, li)
end

local function listItems(p, cat)
  local g = Ped.gender(p)
  local part = Pieces.partOf(cat)
  local listed = Pieces.listed(g, part)
  local hide, jobs, off = listed.hide, listed.jobs, Menu.mode ~= 'gift' and listed.off or {}
  local mine = jobPieces and jobPieces[part]
  local out = {}
  for i = 0, GetPedCollectionsCount(p) - 1 do
    local name = GetPedCollectionName(p, i) or ''
    local count = pieceCount(p, cat, name)
    local hidden, first = {}, {}
    for li = 0, (count or 0) - 1 do
      local k = Pieces.key(name, li)
      local skip
      if mine then skip = not mine[k] else skip = hide[k] or jobs[k] or off[k] end
      if skip or (cat.comp == 10 and Match.isGlove(p, name, li)) then
        hidden[#hidden + 1] = li
      elseif Pieces.placeholder(g, part, name, li, 0) then
        first[#first + 1] = { li = li, tex = Pieces.firstColour(g, part, name, li, texCount(p, cat, name, li)) }
      end
    end
    if count and #hidden < count then out[#out + 1] = { name = name, count = count, hidden = hidden, first = first } end
  end
  return out
end

function Menu.pieces(p, g, key)
  local cat, gloves, out, seen = Pieces.CAT[key], Pieces.gloves(g), {}, {}
  local part = Pieces.partOf(cat)
  local function add(coll, li)
    local k = Pieces.key(coll, li)
    if seen[k] or (cat.comp == 10 and (cat.gloves == true) ~= (gloves.set[k] == true)) then return end
    seen[k] = true
    local x = Pieces.about(g, key, coll, li)
    out[#out + 1] = { key = Pieces.pieceKey(g, part, coll, li), coll = coll, li = li, label = x.label, price = Pieces.listPrice(g, key, coll, li), colours = texCount(p, cat, coll, li),
      job = x.job, hidden = x.hidden, notForSale = x.notForSale, removed = x.removed }
  end
  local list = cat.gear and Pieces.gear(g).list or cat.gloves and gloves.list
  if list then
    for _, x in ipairs(list) do
      local coll = Ped.realColl(p, x.c)
      local n = GetNumberOfPedCollectionDrawableVariations(p, cat.comp, coll)
      if x.l < (n or 0) then add(coll, x.l) end
    end
    return out
  end
  for i = 0, GetPedCollectionsCount(p) - 1 do
    local name = GetPedCollectionName(p, i) or ''
    local count = pieceCount(p, cat, name)
    for li = 0, (count or 0) - 1 do add(name, li) end
  end
  return out
end

function Menu.colours(p, cat, coll, li) return texCount(p, Pieces.CAT[cat], coll, li) end

local function hiddenColours(p, cat, coll, li, count)
  local g, out = Ped.gender(p), {}
  for tex = 0, count - 1 do
    local part = Pieces.partOf(cat)
    if Pieces.hidden(g, part, coll, li, tex) or Pieces.placeholder(g, part, coll, li, tex) then out[#out + 1] = tex end
  end
  return out
end

local function current(p, cat)
  local coll, li, tex
  if cat.prop then coll, li, tex = Ped.getProp(p, cat.prop) else coll, li, tex = Ped.getComp(p, cat.comp) end
  return { coll = coll, li = li, tex = tex, texCount = texCount(p, cat, coll, li) }
end

local function worn(p, cat)
  local cur = current(p, cat)
  if cat.gear then
    if not Pieces.gear(Ped.gender(p)).set[Pieces.key(cur.coll, cur.li)] then cur.li = -1 end
  elseif cat.gloves then
    if not Match.state.glove or not Match.isGlove(p, cur.coll, cur.li) then cur.li = -1 end
  elseif cat.comp then
    if cat.comp == 10 and Match.isGlove(p, cur.coll, cur.li) then cur.li = -1 end
    local off = not cat.keep and (Config.Off[Ped.gender(p)] or {})[cat.comp]
    if off and cur.coll == '' and cur.li == off then cur.li = -1 end
  end
  return cur
end

local function gloveItems(p)
  local items, seen, listed = { { none = true, group = 'none' } }, {}, Pieces.listed(Ped.gender(p), '10')
  for _, x in ipairs(Pieces.gloves(Ped.gender(p)).list) do
    local k = Pieces.key(x.c, x.l)
    if not seen[k] and not listed.hide[k] and not listed.jobs[k] and (Menu.mode == 'gift' or not listed.off[k]) then
      seen[k] = true
      items[#items + 1] = { coll = Ped.realColl(p, x.c), li = x.l, group = 'all' }
    end
  end
  return items
end

local function gearItems(p)
  local mine, hide = jobPieces and jobPieces['8'] or {}, Pieces.listed(Ped.gender(p), '8').hide
  local list, anyJob = Pieces.gear(Ped.gender(p)).list, false
  local function ofJob(x) return x.job and mine[Pieces.key(x.c, x.l)] end
  for _, x in ipairs(list) do anyJob = anyJob or ofJob(x) end
  local items = { { none = true, group = 'none' } }
  for _, x in ipairs(list) do
    if not (hide[Pieces.key(x.c, x.l)] and not x.job) and (ofJob(x) or (not x.job and not anyJob)) then
      local coll = Ped.realColl(p, x.c)
      if coll == '' or GetNumberOfPedCollectionDrawableVariations(p, 8, coll) > x.l then
        items[#items + 1] = { coll = coll, li = x.l, group = x.job and 'job' or 'civ' }
      end
    end
  end
  return items
end

local function catOf(d)
  local cat = type(d) == 'table' and Pieces.CAT[d.cat]
  local p = PlayerPedId()
  if Menu.mode and cat and Ped.gender(p) then return cat, p end
end

RegisterNUICallback('ready', function(_, cb)
  Menu.ready = true
  cb({})
end)

RegisterNUICallback('close', function(_, cb)
  cb({})
  if Menu.mode and Menu.mode ~= 'starter' then
    if Menu.mode == 'gift' then Bridge.ui.call('giftDone') end
    Menu.close()
  end
end)

RegisterNUICallback('items', function(d, cb)
  local cat, p = catOf(d)
  if not cat then cb({}) return end
  local cur = worn(p, cat)
  if cat.gear then cb({ items = gearItems(p), current = cur })
  elseif cat.gloves then cb({ items = gloveItems(p), current = cur })
  else cb({ collections = listItems(p, cat), current = cur }) end
end)

RegisterNUICallback('strip', function(d, cb)
  if Menu.mode and STRIP[d.part] then strip(PlayerPedId(), d.part, d.on == true) end
  cb({ strip = stripState() })
end)

RegisterNUICallback('wear', function(d, cb)
  local cat, p = catOf(d)
  if not cat then cb({}) return end
  local g = Ped.gender(p)
  local coll, li, tex = Ped.realColl(p, tostring(d.coll or '')), Pieces.whole(d.li, 0, 4095) or 0, Pieces.whole(d.tex, 0, 25) or 0
  if cat.comp then stripForget(cat.comp) end
  if not d.none then Ped.setPiece(p, cat, coll, li, tex)
  elseif cat.prop then ClearPedProp(p, cat.prop)
  elseif cat.gear then Ped.setComp(p, 8, '', Config.NoUndershirt[g], 0)
  else Ped.setComp(p, cat.comp, '', (Config.Off[g] or {})[cat.comp] or 0, 0) end
  if cat.gloves then Match.state.glove = not d.none and { coll, li, tex } or nil
  elseif cat.comp == 10 then Match.state.glove = nil end
  if cat.comp == 11 and Match.state.shirt == 'manual' then Match.state.shirt, Match.state.shirtTex = 'auto', 0 end
  local info = Match.auto(p)
  local count = d.none and 0 or texCount(p, cat, coll, li)
  cb({ texCount = count, skip = hiddenColours(p, cat, coll, li, count), match = info, state = matchState(), strip = stripState() })
end)

local SHIRT_MODES = { auto = true, tee = true, bu = true, crop = true, none = true, manual = true }

RegisterNUICallback('shirt', function(d, cb)
  if SHIRT_MODES[d.mode] then Match.state.shirt = d.mode end
  if d.tex ~= nil then Match.state.shirtTex = d.tex == 1 and 1 or 0 end
  cb({ match = Match.auto(PlayerPedId()), state = matchState() })
end)

RegisterNUICallback('arm', function(d, cb)
  Match.state.arm = d.mode == 'manual' and 'manual' or 'auto'
  cb({ match = Match.auto(PlayerPedId()), state = matchState() })
end)

RegisterNUICallback('match', function(_, cb) cb({ match = Match.auto(PlayerPedId()), state = matchState() }) end)

RegisterNUICallback('cam', function(d, cb)
  Camera.move(d)
  cb({})
end)

Bridge.onReady(function()
  Bridge.framework.onUnloaded(function()
    if not Menu.mode then return end
    stripped, jobPieces = {}, nil
    Menu.hide()
  end)
end)

AddEventHandler('onResourceStop', function(r)
  if r ~= RES or not Menu.mode then return end
  Menu.hide()
end)

RegisterCommand('wardrobedebug', function()
  local p = PlayerPedId()
  local g = Ped.gender(p)
  for _, c in ipairs({ 3, 8, 10, 11 }) do
    local coll, li, tex = Ped.getComp(p, c)
    print(('[%s] comp %d: %s #%d colour %d (global %d)'):format(RES, c, coll == '' and 'game' or coll, li, tex, GetPedDrawableVariation(p, c)))
  end
  if not g then return end
  local tc, tl = Ped.getComp(p, 11)
  local ac, al = Ped.getComp(p, 3)
  local hl, k, glove = Pieces.handless(g), Pieces.key(ac, al), Match.state.glove
  print(('[%s] top known %s, arm mode %s, glove %s'):format(RES, tostring(Pieces.match(g).tops[Pieces.key(tc, tl)] ~= nil), Match.state.arm,
    glove and Pieces.key(glove[1], glove[2]) or 'none'))
  print(('[%s] arm %s: copy without hands %s, is a copy %s'):format(RES, k, hl.to[k] and Pieces.key(hl.to[k][1], hl.to[k][2]) or 'none', tostring(hl.from[k] ~= nil)))
end, false)
