local H = require('harness')

local QB = '{"face":{"item":21,"texture":3},"hair":{"item":12,"texture":5},"pants":{"item":25,"texture":1}}'
local ESX = '{"sex":1,"mom":21,"hair_1":11,"torso_1":40}'
local ILL = '{"model":"mp_m_freemode_01","headBlend":{"shapeFirst":3},"faceFeatures":{},"headOverlays":{},"hair":{"style":1},"components":[],"props":[]}'

local function server(framework, rows)
  local db = { rows = rows, backup = nil, log = {}, notes = {} }
  local key = framework == 'esx' and 'identifier' or 'id'
  local function q(sql, v)
    db.log[#db.log + 1] = sql
    if sql:find('information_schema', 1, true) then return db.backup and 1 or 0 end
    if sql:find('CREATE TABLE', 1, true) then
      db.backup = {}
      for _, r in ipairs(db.rows) do db.backup[#db.backup + 1] = { key = r[key], skin = r.skin, model = r.model } end
      return 1
    end
    if sql:find(' JOIN ', 1, true) then
      for _, b in ipairs(db.backup) do
        for _, r in ipairs(db.rows) do if r[key] == b.key then r.skin, r.model = b.skin, b.model end end
      end
      return #db.backup
    end
    if sql:find('^SELECT') then return db.rows end
  end
  local e = H.new({ globals = {
    MySQL = {
      scalar = { await = q }, query = { await = q }, update = { await = q },
      transaction = { await = function(list)
        for _, x in ipairs(list) do
          for _, r in ipairs(db.rows) do
            if r[key] == x.values[#x.values] then r.skin = x.values[1] if framework ~= 'esx' then r.model = x.values[2] end end
          end
        end
        return true
      end },
    },
  } })
  e.Config = { Locale = 'en' }
  e.load('shared/locale.lua')
  e.load('shared/look.lua')
  e.load('server/convert.lua')
  local commands = {}
  e.Bridge = { names = { framework = framework }, onReady = function(fn) fn() end,
    framework = { isAdmin = function(src) return src == 9 end },
    ui = { command = function(n, o, fn) commands[n] = fn end, notify = function(src, kind, k, ...) db.notes[#db.notes + 1] = { src, k, ... } end } }
  e.Audit = { add = function() end, admin = function() return 'admin' end }
  e.OldClothes = { MODES = { clothes = function(src) db.notes[#db.notes + 1] = { src, 'clothes' } return true end } }
  e.load('server/import.lua')
  return e, db, function(src, mode) commands.importlooks(src, { mode = mode }) end
end

H.test('import: the check counts each kind and changes nothing', function()
  local rows = { { id = 1, model = '1885233650', skin = QB }, { id = 2, model = 'mp_m_freemode_01', skin = ILL }, { id = 3, model = 'x', skin = 'not json' }, { id = 4, model = 'x', skin = '' } }
  local e, db, run = server('qbox', rows)
  run(9, 'check')
  H.eq(db.notes[1], { 9, 'import_report', 4, 1, 1, 1, 0, 2 })
  H.eq({ rows[1].skin, db.backup }, { QB, nil })
  run(5, 'check')
  H.eq(#db.notes, 1)
end)

H.test('import: run keeps one untouched backup, converts old rows in one go, and undo puts them back', function()
  local rows = { { id = 1, model = '1885233650', skin = QB }, { id = 2, model = 'mp_m_freemode_01', skin = ILL } }
  local e, db, run = server('qbox', rows)
  run(0, 'run')
  local a = e.json.decode(rows[1].skin)
  H.eq({ rows[1].model, a.headBlend.shapeFirst, a.hair.style, rows[2].skin }, { 'mp_m_freemode_01', 21, 12, ILL })
  H.eq({ db.backup[1].skin, db.backup[1].model }, { QB, '1885233650' })
  local first = db.backup
  run(0, 'run')
  H.ok(db.backup == first)
  run(0, 'undo')
  H.eq({ rows[1].skin, rows[1].model }, { QB, '1885233650' })
end)

H.test('import: ESX users are converted by identifier; WHIP and an undo without a backup do nothing', function()
  local rows = { { identifier = 'char1:abc', skin = ESX } }
  local e, db, run = server('esx', rows)
  run(9, 'run')
  H.eq(e.json.decode(rows[1].skin).model, 'mp_f_freemode_01')
  local _, db2, run2 = server('whip', {})
  run2(9, 'run')
  H.eq(db2.notes[1][2], 'import_none')
  local _, db3, run3 = server('qbox', { { id = 1, model = '1885233650', skin = QB } })
  run3(9, 'undo')
  H.eq(db3.notes[1][2], 'import_no_backup')
end)

H.test('import: on ox_core the looks are illenium rows in playerskins, keyed by charId', function()
  local rows = { { id = 1, model = '1885233650', skin = QB } }
  local e, _, run = server('ox_core', rows)
  run(9, 'run')
  H.eq({ rows[1].model, e.json.decode(rows[1].skin).model }, { 'mp_m_freemode_01', 'mp_m_freemode_01' })
end)

H.test('import: the clothes modes go to the clothing import', function()
  local _, db, run = server('qbox', {})
  run(9, 'clothes')
  H.eq(db.notes[1], { 9, 'clothes' })
end)
