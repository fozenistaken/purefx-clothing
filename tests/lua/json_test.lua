local H = require('harness')
local json = require('json')

H.test('the test json writes a list only for keys 1 to n, the same on Lua 5.4 and 5.5', function()
  H.ok(json.encode({ 'a', 'b' }) == '["a","b"]')
  H.ok(json.encode({}) == '[]')
  H.ok(json.encode({ [2] = 'x', [3] = false }) == '{"2":"x","3":false}')
  local grown = {}
  grown[2], grown[3] = 'x', false
  H.ok(json.encode(grown) == json.encode({ [2] = 'x', [3] = false }))
  H.ok(json.encode({ 1, 2, name = 'n' }) == '{"1":1,"2":2,"name":"n"}')
end)
