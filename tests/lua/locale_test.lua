local H = require('harness')
local json = require('json')

local function locale(name) return json.decode(H.readFile(H.resource .. 'locales/' .. name .. '.json')) end

H.test('English and Turkish have the same keys and the same placeholders', function()
  local en, tr = locale('en'), locale('tr')
  for k, v in pairs(en) do
    H.ok(tr[k], 'tr ' .. k)
    H.eq(select(2, tr[k]:gsub('%%s', '')), select(2, v:gsub('%%s', '')), 'placeholders of ' .. k)
  end
  for k in pairs(tr) do H.ok(en[k], 'en ' .. k) end
end)

H.test('no setting stands twice in the config', function()
  local seen = {}
  for name in ('\n' .. H.readFile(H.resource .. 'config.lua')):gmatch('\nConfig%.(%w+) =') do
    H.no(seen[name], name)
    seen[name] = true
  end
  H.ok(seen.ItemWeight)
end)

local function env(lang, files)
  local e = H.new({ files = files })
  e.Config = { Locale = lang }
  e.load('shared/locale.lua')
  return e
end

H.test('a text comes from the chosen language, then English, then the key', function()
  local e = env('tr', { ['locales/tr.json'] = '{"a":"bir %s"}', ['locales/en.json'] = '{"a":"one %s","b":"two"}' })
  H.eq(e.L('a', 5), 'bir 5')
  H.eq(e.L('b'), 'two')
  H.eq(e.L('c'), 'c')
end)

H.test('an unknown language is English', function()
  H.eq(env('xx', { ['locales/xx.json'] = false, ['locales/en.json'] = '{"b":"two"}' }).L('b'), 'two')
end)

H.test('every text the code asks for exists', function()
  local en = locale('en')
  local files = { 'shared/bridge.lua', 'shared/pieces.lua', 'server/worn.lua', 'server/store.lua', 'server/starter.lua', 'server/rooms.lua',
    'server/admin.lua', 'client/menu.lua', 'client/store.lua', 'client/rooms.lua', 'client/screen.lua' }
  for _, f in ipairs(files) do
    for key in (H.readFile(H.resource .. f) or ''):gmatch("L%('([%w_]+)'[,)]") do H.ok(en[key], f .. ' uses ' .. key) end
    for key in (H.readFile(H.resource .. f) or ''):gmatch("notify%([%w_]+, '%w+', '([%w_]+)'") do H.ok(en[key], f .. ' uses ' .. key) end
  end
end)
