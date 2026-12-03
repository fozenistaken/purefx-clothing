local M = {}

local ESC = { ['"'] = '\\"', ['\\'] = '\\\\', ['\n'] = '\\n', ['\t'] = '\\t', ['\r'] = '\\r' }

function M.encode(v)
  local t = type(v)
  if t == 'nil' then return 'null' end
  if t == 'boolean' or t == 'number' then return tostring(v) end
  if t == 'string' then return '"' .. v:gsub('["\\\n\t\r]', ESC) .. '"' end
  assert(t == 'table', 'cannot encode a ' .. t)
  local out, keys, list = {}, {}, true
  for k in pairs(v) do keys[#keys + 1] = k end
  for i = 1, #keys do if v[i] == nil then list = false break end end
  if list then
    for i = 1, #keys do out[i] = M.encode(v[i]) end
    return '[' .. table.concat(out, ',') .. ']'
  end
  table.sort(keys, function(a, b) return tostring(a) < tostring(b) end)
  for i, k in ipairs(keys) do out[i] = M.encode(tostring(k)) .. ':' .. M.encode(v[k]) end
  return '{' .. table.concat(out, ',') .. '}'
end

function M.decode(s)
  assert(type(s) == 'string' and s:find('%S'), 'nothing to decode')
  local i = 1
  local function ws() i = s:find('[^ \t\r\n]', i) or #s + 1 end
  local value
  local function str()
    local out, j = {}, i + 1
    while true do
      local c = s:sub(j, j)
      assert(c ~= '', 'open string')
      if c == '"' then i = j + 1 return table.concat(out) end
      if c == '\\' then
        local n = s:sub(j + 1, j + 1)
        if n == 'u' then out[#out + 1] = utf8.char(tonumber(s:sub(j + 2, j + 5), 16)) j = j + 6
        else out[#out + 1] = ({ n = '\n', t = '\t', r = '\r', b = '\b', f = '\f' })[n] or n j = j + 2 end
      else out[#out + 1] = c j = j + 1 end
    end
  end
  local function list(close, one)
    i = i + 1 ws()
    if s:sub(i, i) == close then i = i + 1 return end
    while true do
      one() ws()
      local d = s:sub(i, i) i = i + 1
      if d == close then return end
      assert(d == ',', 'bad list')
    end
  end
  function value()
    ws()
    local c, t = s:sub(i, i), {}
    if c == '{' then
      list('}', function() ws() local k = str() ws() i = i + 1 t[k] = value() end)
      return t
    elseif c == '[' then
      list(']', function() t[#t + 1] = value() end)
      return t
    elseif c == '"' then return str()
    elseif s:sub(i, i + 3) == 'true' then i = i + 4 return true
    elseif s:sub(i, i + 4) == 'false' then i = i + 5 return false
    elseif s:sub(i, i + 3) == 'null' then i = i + 4 return nil end
    local num = assert(s:match('^-?[%d%.eE+-]+', i), 'bad value')
    i = i + #num
    return math.tointeger(tonumber(num)) or tonumber(num)
  end
  return value()
end

return M
