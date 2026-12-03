Ped = { COMPS = { 1, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, PROPS = { 0, 1, 2, 6, 7 } }

local spelled = {}

function Ped.realColl(p, coll)
  if coll == nil or coll == '' or coll == 'base' then return '' end
  local model = GetEntityModel(p)
  if not spelled[model] then
    spelled[model] = {}
    for i = 0, GetPedCollectionsCount(p) - 1 do
      local n = GetPedCollectionName(p, i) or ''
      spelled[model][n:lower()] = n
    end
  end
  return spelled[model][coll:lower()] or coll
end

function Ped.gender(p)
  local m = GetEntityModel(p)
  if m == `mp_f_freemode_01` then return 'f' end
  if m == `mp_m_freemode_01` then return 'm' end
  return nil
end

function Ped.setComp(p, comp, coll, li, tex)
  if coll == '' then SetPedComponentVariation(p, comp, li, tex or 0, 0)
  else SetPedCollectionComponentVariation(p, comp, coll, li, tex or 0, 0) end
end

function Ped.setProp(p, anchor, coll, li, tex)
  if li == nil or li < 0 then ClearPedProp(p, anchor) return end
  if coll == '' then SetPedPropIndex(p, anchor, li, tex or 0, true)
  else SetPedCollectionPropIndex(p, anchor, coll, li, tex or 0, true) end
end

function Ped.setPiece(p, def, coll, li, tex)
  if def.prop then SetPedCollectionPropIndex(p, def.prop, coll, li, tex or 0, true)
  else SetPedCollectionComponentVariation(p, def.comp, coll, li, tex or 0, 0) end
end

function Ped.getComp(p, comp)
  return GetPedDrawableVariationCollectionName(p, comp) or '', GetPedDrawableVariationCollectionLocalIndex(p, comp), GetPedTextureVariation(p, comp)
end

function Ped.getProp(p, anchor)
  if GetPedPropIndex(p, anchor) < 0 then return '', -1, 0 end
  return GetPedPropCollectionName(p, anchor) or '', GetPedPropCollectionLocalIndex(p, anchor), GetPedPropTextureIndex(p, anchor)
end

function Ped.look()
  local p, out = PlayerPedId(), {}
  for _, c in ipairs(Ped.COMPS) do out[tostring(c)] = { Ped.getComp(p, c) } end
  for _, a in ipairs(Ped.PROPS) do out['p' .. a] = { Ped.getProp(p, a) } end
  return out
end

function Ped.putLook(look, ped)
  local p = ped or PlayerPedId()
  for part, v in pairs(look) do
    local coll = Ped.realColl(p, v[1])
    local anchor = part:match('^p(%d+)$')
    if anchor then Ped.setProp(p, tonumber(anchor), coll, v[2], v[3]) else Ped.setComp(p, tonumber(part), coll, v[2], v[3]) end
  end
end
