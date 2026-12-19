-- Export extension bundled with the full Auctionator 360 source.
local function message(text) print("|cff33ff99AuctionatorDT|r " .. text) end
local function quote(value)
  return '"' .. tostring(value):gsub('[%z\1-\31\\"]', function(c)
    if c == '"' then return '\\"' end
    if c == '\\' then return '\\\\' end
    return string.format('\\u%04x', string.byte(c))
  end) .. '"'
end
local function json(value)
  if type(value) == 'string' then return quote(value) end
  if type(value) == 'number' then return tostring(value) end
  if type(value) == 'boolean' then return tostring(value) end
  local parts = {}
  for key, item in pairs(value) do parts[#parts + 1] = quote(key) .. ':' .. json(item) end
  table.sort(parts)
  return '{' .. table.concat(parts, ',') .. '}'
end

local latestPayload
local function buildExport(rows)
  if type(rows) ~= 'table' then return end
  local now = time()
  local clientVersion, clientBuild, _, interfaceVersion = GetBuildInfo()
  local listings, skipped = {}, 0
  for index, row in ipairs(rows) do
    local info = row.replicateInfo or row.auctionInfo
    local link = row.itemLink
    if info and type(link) == 'string' and info[17] and info[17] > 0 and info[3] and info[3] > 0 then
      local getInfo = C_Item and C_Item.GetItemInfo or GetItemInfo
      local details = getInfo and { getInfo(link) } or {}
      listings[#listings + 1] = json({
        sourceIndex = index, itemId = info[17], itemLink = link,
        name = info[1], qualityId = info[4], quantity = info[3],
        bidCopper = info[11] and info[11] > 0 and info[11] or info[8],
        buyoutCopper = info[10] and info[10] > 0 and info[10] or nil,
        timeLeft = row.timeLeft and tostring(row.timeLeft) or nil,
        itemLevel = details[4], requiredLevel = details[5],
        vendorSellPriceCopper = details[11], classId = details[12], subclassId = details[13],
        rawAuctionInfo = info
      })
    else skipped = skipped + 1 end
    if index % 250 == 0 then coroutine.yield() end
  end
  -- Empty results are not evidence that the entire market is empty.
  if #listings == 0 then message('未取得有效挂单，保留上次导出。'); return end
  local meta = json({ schemaVersion = 1, capturedAt = now, locale = GetLocale(),
    realm = GetRealmName(), faction = UnitFactionGroup('player'),
    clientVersion = clientVersion, clientBuild = clientBuild, interfaceVersion = interfaceVersion,
    gameVersion = 'forever', source = 'AuctionatorDT',
    coverage = 'auctionator-full-scan-results',
    scanId = (UnitGUID('player') or GetRealmName()) .. ':' .. now .. ':' .. GetTime(),
    skippedCount = skipped, sourceCount = #rows })
  local payload = meta:sub(1, -2) .. ',"listings":[' .. table.concat(listings, ',') .. ']}'
  -- Hex keeps SavedVariables parsing data-only: the decoder never executes Lua.
  local hexParts = {}
  for start = 1, #payload, 32768 do
    hexParts[#hexParts + 1] = payload:sub(start, start + 32767):gsub('.', function(c) return string.format('%02x', string.byte(c)) end)
    coroutine.yield()
  end
  AuctionatorDT_Export = table.concat(hexParts)
  latestPayload = payload
  message('已准备 ' .. #listings .. ' 条挂单（跳过 ' .. skipped .. ' 条）。/adt export 复制 JSON；/reload 保存到磁盘。')
end

local listener = {}
local exportGeneration = 0
function listener:ReceiveEvent(_, rows)
  exportGeneration = exportGeneration + 1
  local generation = exportGeneration
  local worker = coroutine.create(function() buildExport(rows) end)
  local function step()
    if generation ~= exportGeneration then return end
    local success, err = coroutine.resume(worker)
    if not success then message('导出失败，保留上次数据：' .. tostring(err)); return end
    if coroutine.status(worker) ~= 'dead' then C_Timer.After(0, step) end
  end
  step()
end

local frame = CreateFrame('Frame')
frame:RegisterEvent('PLAYER_LOGIN')
frame:SetScript('OnEvent', function()
  if not (Auctionator and Auctionator.EventBus and Auctionator.FullScan and Auctionator.FullScan.Events) then
    message('未找到兼容的 Auctionator 全量扫描接口。'); return
  end
  Auctionator.EventBus:Register(listener, { Auctionator.FullScan.Events.ScanComplete })
  message('已监听 Auctionator 全量扫描。扫描后 /adt export 复制 JSON，或 /reload 保存。')
end)
local exportFrame
local function showExport()
  if not latestPayload and type(AuctionatorDT_Export) == 'string' then
    if #AuctionatorDT_Export % 2 ~= 0 or AuctionatorDT_Export:find('[^0-9a-f]') then
      message('保存的数据损坏，请重新全量扫描。'); return
    end
    latestPayload = AuctionatorDT_Export:gsub('..', function(hex) return string.char(tonumber(hex, 16)) end)
  end
  if not latestPayload then message('尚无导出，请先执行 Auctionator 全量扫描。'); return end
  if not exportFrame then
    exportFrame = CreateFrame('Frame', 'AuctionatorDTExportFrame', UIParent, 'BasicFrameTemplateWithInset')
    exportFrame:SetSize(720, 480)
    exportFrame:SetPoint('CENTER')
    exportFrame:SetFrameStrata('DIALOG')
    exportFrame.TitleText:SetText('AuctionatorDT：Ctrl+A / Ctrl+C 复制 JSON，Esc 关闭')
    exportFrame:SetMovable(true)
    exportFrame:EnableMouse(true)
    exportFrame:RegisterForDrag('LeftButton')
    exportFrame:SetScript('OnDragStart', exportFrame.StartMoving)
    exportFrame:SetScript('OnDragStop', exportFrame.StopMovingOrSizing)
    local scroll = CreateFrame('ScrollFrame', nil, exportFrame, 'UIPanelScrollFrameTemplate')
    scroll:SetPoint('TOPLEFT', 16, -36)
    scroll:SetPoint('BOTTOMRIGHT', -34, 16)
    local edit = CreateFrame('EditBox', nil, scroll)
    edit:SetMultiLine(true)
    edit:SetFontObject(ChatFontNormal)
    edit:SetWidth(650)
    edit:SetAutoFocus(false)
    edit:SetMaxLetters(0)
    edit:SetScript('OnEscapePressed', function() exportFrame:Hide() end)
    scroll:SetScrollChild(edit)
    exportFrame.edit = edit
    table.insert(UISpecialFrames, 'AuctionatorDTExportFrame')
  end
  exportFrame:Show()
  exportFrame.edit:SetText(latestPayload)
  exportFrame.edit:SetFocus()
  exportFrame.edit:HighlightText()
end
SLASH_AUCTIONATORDT1 = '/adt'
SlashCmdList.AUCTIONATORDT = function(command)
  if command:match('^%s*export%s*$') then showExport(); return end
  message(AuctionatorDT_Export and '已有导出；/adt export 复制 JSON；/reload 保存到磁盘。' or '尚无导出，请在 Auctionator 中执行全量扫描。')
end
