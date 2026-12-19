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
local status = { phase = 'idle', text = '尚未开始本次扫描。' }
local lastNotice = 0
local progressSource = {}
local function updateExportProgress(phase, done, total)
  local ratio = total and total > 0 and math.min(1, done / total) or 0
  local ranges = { grouping = {0,45}, sorting = {45,45}, serializing = {45,75}, encoding = {75,99}, finalizing = {99,99} }
  local range = ranges[phase]
  local text = range and (math.floor(range[1] + (range[2] - range[1]) * ratio) .. '%')
    or (phase == 'ready' and '100%' or phase == 'scanning' and '等待扫描' or phase == 'empty' and '无有效数据' or '失败')
  Auctionator.DTExportProgress = text
  Auctionator.EventBus:Fire(progressSource, 'auctionatordt_export_progress', text)
end
local function progress(phase, label, done, total)
  local changed = status.phase ~= phase
  status.phase = phase
  updateExportProgress(phase, done, total)
  status.text = label
  if total and total > 0 then
    status.text = label .. ' ' .. math.floor(math.min(1, done / total) * 100) .. '%（' .. done .. '/' .. total .. '）'
  end
  if changed or GetTime() - lastNotice >= 5 then
    message(status.text .. '；/adt 随时查看进度，请等导出完成后再 /reload。')
    lastNotice = GetTime()
  end
end
local function finish(phase, text)
  status.phase, status.text = phase, text
  updateExportProgress(phase)
  message(text)
end
local function showStatus()
  if status.phase == 'idle' then
    message(AuctionatorDT_Export and '已有保存的历史导出；本次尚未扫描。/adt export 查看历史数据。' or '尚无导出，请执行全量扫描。')
  else
    message(status.text)
  end
end
local function buildExport(rows)
  if type(rows) ~= 'table' then error('未收到有效扫描数据') end
  progress('grouping', '正在合并挂单', 0, #rows)
  coroutine.yield()
  local now = time()
  local clientVersion, clientBuild, _, interfaceVersion = GetBuildInfo()
  local groups, skipped = {}, 0
  for index, row in ipairs(rows) do
    local info = row.replicateInfo or row.auctionInfo
    local link = row.itemLink
    if info and type(link) == 'string' and info[17] and info[17] > 0 and info[3] and info[3] > 0 then
      local getInfo = C_Item and C_Item.GetItemInfo or GetItemInfo
      local details = getInfo and { getInfo(link) } or {}
      local copper = info[10] and info[10] > 0 and math.floor(info[10] / info[3]) or nil
      local itemString = link:match('|H(item:[^|]*)|h')
      if not itemString then skipped = skipped + 1
      else
        local key = itemString .. ':' .. (copper and string.format('%.0f', copper) or 'unpriced')
        local entry = groups[key]
        if not entry then
          entry = { itemId = info[17], itemLink = link, name = info[1], qualityId = info[4],
            quantity = 0, sourceListingCount = 0, unitPriceCopper = copper,
            itemLevel = details[4], requiredLevel = details[5], vendorSellPriceCopper = details[11],
            classId = details[12], subclassId = details[13] }
          groups[key] = entry
        end
        entry.quantity = entry.quantity + info[3]
        entry.sourceListingCount = entry.sourceListingCount + 1
        if entry.quantity > 9007199254740991 then error('汇总数量超出精确范围') end
      end
    else skipped = skipped + 1 end
    if index % 250 == 0 then
      progress('grouping', '正在合并挂单', index, #rows)
      coroutine.yield()
    end
  end
  local keys, listings = {}, {}
  for key in pairs(groups) do keys[#keys + 1] = key end
  progress('sorting', '正在整理价格档位')
  coroutine.yield()
  table.sort(keys)
  progress('serializing', '正在生成导出数据', 0, #keys)
  coroutine.yield()
  for index, key in ipairs(keys) do
    groups[key].sourceIndex = index
    listings[index] = json(groups[key])
    if index % 250 == 0 then
      progress('serializing', '正在生成导出数据', index, #keys)
      coroutine.yield()
    end
  end
  -- Empty results are not evidence that the entire market is empty.
  if #listings == 0 then finish('empty', '本次未取得有效挂单，未生成新导出；保留上次数据。'); return end
  local meta = json({ schemaVersion = 3, capturedAt = now, locale = GetLocale(),
    realm = GetRealmName(), faction = UnitFactionGroup('player'),
    clientVersion = clientVersion, clientBuild = clientBuild, interfaceVersion = interfaceVersion,
    gameVersion = 'forever', source = 'AuctionatorDT',
    coverage = 'auctionator-full-scan-results',
    scanId = (UnitGUID('player') or GetRealmName()) .. ':' .. now .. ':' .. GetTime(),
    skippedCount = skipped, sourceCount = #rows })
  local payload = meta:sub(1, -2) .. ',"listings":[' .. table.concat(listings, ',') .. ']}'
  -- Hex keeps SavedVariables parsing data-only: the decoder never executes Lua.
  local hexParts = {}
  progress('encoding', '正在编码导出文件', 0, #payload)
  coroutine.yield()
  for start = 1, #payload, 32768 do
    hexParts[#hexParts + 1] = payload:sub(start, start + 32767):gsub('.', function(c) return string.format('%02x', string.byte(c)) end)
    progress('encoding', '正在编码导出文件', math.min(start + 32767, #payload), #payload)
    coroutine.yield()
  end
  progress('finalizing', '正在整理最终导出文件')
  coroutine.yield()
  AuctionatorDT_Export = table.concat(hexParts)
  latestPayload = payload
  finish('ready', '本次导出完成：已准备 ' .. #listings .. ' 组价格档位（跳过 ' .. skipped .. ' 条）。/adt export 复制 JSON；请 /reload 保存到磁盘。')
end

local listener = {}
local exportGeneration = 0
function listener:ReceiveEvent(event, rows)
  local events = Auctionator.FullScan.Events
  if event == events.ScanStart then
    exportGeneration = exportGeneration + 1
    progress('scanning', '正在全量扫描', 0, 100)
    return
  elseif event == events.ScanProgress then
    if status.phase == 'scanning' and type(rows) == 'number' then
      progress('scanning', '正在全量扫描', math.floor(math.max(0, math.min(1, rows)) * 100), 100)
    end
    return
  elseif event == events.ScanFailed then
    exportGeneration = exportGeneration + 1
    finish('failed', '本次扫描失败，未生成新导出；保留上次数据，请重新扫描。')
    return
  elseif event ~= events.ScanComplete then return end
  exportGeneration = exportGeneration + 1
  local generation = exportGeneration
  local worker = coroutine.create(function() buildExport(rows) end)
  local function step()
    if generation ~= exportGeneration then return end
    local success, err = coroutine.resume(worker)
    if not success then finish('failed', '本次导出失败，保留上次数据：' .. tostring(err)); return end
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
  local events = Auctionator.FullScan.Events
  Auctionator.EventBus:RegisterSource(progressSource, 'AuctionatorDT Export')
  Auctionator.EventBus:Register(listener, { events.ScanStart, events.ScanProgress, events.ScanComplete, events.ScanFailed })
  message('已监听全量扫描；/adt 查看进度，等“本次导出完成”后 /reload 保存。')
end)
local exportFrame
local function showExport()
  if status.phase ~= 'idle' and status.phase ~= 'ready' then
    showStatus()
    message('本次新导出尚未就绪，暂不打开历史数据。')
    return
  end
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
  showStatus()
end
