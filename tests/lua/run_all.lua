HERE = (arg and arg[0] or ''):match('^(.*[/\\])') or './'
package.path = HERE .. '?.lua;' .. package.path
local H = require('harness')
local FILES = { 'json', 'bridge','locale', 'pieces', 'guard', 'db', 'worn', 'qbox', 'qbcore', 'esx', 'ox_inventory', 'qb_inventory', 'none', 'oxlib', 'store', 'rooms', 'remap', 'dress', 'motion', 'camera', 'illenium', 'qb_clothing', 'esx_creator', 'whip', 'menu', 'screen', 'pack', 'api', 'tryon', 'blips', 'admin_client', 'admin_api', 'start', 'look', 'creator', 'shops', 'hair', 'compat', 'convert', 'import', 'fades', 'places_import', 'boss', 'outfits', 'ox_core', 'oldclothes', 'peds' }
local only = arg and arg[1]
local failed, count = 0, 0
for _, name in ipairs(FILES) do
  if not only or name == only then
    H.file = name
    local chunk, why = loadfile(HERE .. name .. '_test.lua')
    if chunk then
      chunk()
    else
      print('FAIL ' .. name .. ': ' .. why)
      failed = failed + 1
    end
  end
end
for _, t in ipairs(H.tests) do
  count = count + 1
  H.nuiBad = {}
  local ok, why = xpcall(t.fn, function(e) return type(e) == 'string' and e or debug.traceback(tostring(e)) end)
  if ok and #H.nuiBad > 0 then ok, why = false, 'a page callback replied with a table FiveM cannot send: ' .. H.nuiBad[1] end
  if not ok then
    failed = failed + 1
    print(('FAIL %s: %s\n     %s'):format(t.file, t.name, why))
  end
end
print(('%d tests, %d failed'):format(count, failed))
os.exit(failed == 0 and 0 or 1)
