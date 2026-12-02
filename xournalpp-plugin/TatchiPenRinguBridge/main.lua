-- TatchiPenRinguBridge: Reliable bridge plugin for TatchiPen Ringu Stylus Action Ring on Windows 11
-- Communicates via atomic command/state files in %LOCALAPPDATA%\TatchiPenRingu\bridge\
-- Triggered via layout-independent GTK accelerators (works in English, Hebrew, or any keyboard layout).

local BRIDGE_DIR = nil
local CMD_FILE = nil
local ACK_FILE = nil
local ACK_TMP = nil
local LAST_SAVED_PATH = ""

local function initPaths()
  if BRIDGE_DIR ~= nil then return end
  local localAppData = os.getenv("LOCALAPPDATA") or os.getenv("TEMP") or "."
  BRIDGE_DIR = localAppData .. "\\TatchiPenRingu\\bridge"
  CMD_FILE = BRIDGE_DIR .. "\\cmd.txt"
  ACK_FILE = BRIDGE_DIR .. "\\ack.json"
  ACK_TMP = BRIDGE_DIR .. "\\ack.json.tmp"
end

function initUi()
  initPaths()
  app.registerUi({
    menu = "TatchiPen Ringu: Execute Ring Action",
    callback = "executeCommand",
    accelerator = "<Control><Alt><Shift>F9"
  })
  app.registerUi({
    menu = "TatchiPen Ringu: Sync Active State",
    callback = "syncState",
    accelerator = "<Control><Alt><Shift>F10"
  })
  -- Never query ActionDatabase/ToolInfo during initUi() (Control::Control hasn't constructed ActionDatabase yet).
  local f = io.open(ACK_TMP, "w")
  if f then
    f:write('{"nonce":"init","ok":true,"error":"","tool":"unknown","color":-1,"penColor":-1,"penSize":"","penLineStyle":"plain","penFill":false,"highlighterColor":-1,"highlighterSize":"","highlighterFill":false,"fillActive":false,"eraserType":"","eraserSize":"","drawingType":"","setsquare":false,"compass":false,"gridSnap":false,"rotSnap":false,"fullscreen":false,"sidebarVisible":false,"zoom":1.0,"page":1,"pageCount":1,"pageBg":"","xoppFilename":"","savedPath":""}')
    f:close()
    local ok = pcall(app.glib_rename, ACK_TMP, ACK_FILE)
    if not ok then
      os.remove(ACK_FILE)
      os.rename(ACK_TMP, ACK_FILE)
    end
  end
end

local function jsonEscape(s)
  if s == nil then return "" end
  s = tostring(s)
  s = s:gsub("\\", "\\\\")
  s = s:gsub('"', '\\"')
  s = s:gsub("\r", "")
  s = s:gsub("\n", "\\n")
  return s
end

local function readBoolAction(name)
  local ok, val = pcall(app.getActionState, name)
  if ok and type(val) == "boolean" then
    return val
  end
  return false
end

local function readActiveState()
  local state = {
    tool = "unknown",
    color = -1,
    penColor = -1,
    penSize = "",
    penLineStyle = "plain",
    penFill = false,
    highlighterColor = -1,
    highlighterSize = "",
    highlighterFill = false,
    fillActive = false,
    eraserType = "",
    eraserSize = "",
    drawingType = "",
    setsquare = false,
    compass = false,
    gridSnap = false,
    rotSnap = false,
    fullscreen = false,
    sidebarVisible = false,
    zoom = 1.0,
    page = 1,
    pageCount = 1,
    pageBg = "",
    xoppFilename = ""
  }

  local okActive, active = pcall(app.getToolInfo, "active")
  if okActive and type(active) == "table" then
    if active["type"] then state.tool = tostring(active["type"]) end
    if type(active["color"]) == "number" then state.color = math.floor(active["color"]) end
    if active["drawingType"] then state.drawingType = tostring(active["drawingType"]) end
    if type(active["filled"]) == "boolean" then
      state.fillActive = active["filled"]
    elseif type(active["fillOpacity"]) == "number" and active["fillOpacity"] >= 0 then
      -- Xournal++ 1.3.8 getToolInfo("active") exposes fillOpacity; action state below overrides authoritatively
      state.fillActive = active["fillOpacity"] > 0
    end
  end

  local okPen, pen = pcall(app.getToolInfo, "pen")
  if okPen and type(pen) == "table" then
    if type(pen["color"]) == "number" then state.penColor = math.floor(pen["color"]) end
    if type(pen["size"]) == "table" and pen["size"]["name"] then
      state.penSize = tostring(pen["size"]["name"])
    elseif type(pen["size"]) == "string" then
      state.penSize = pen["size"]
    end
    if type(pen["lineStyle"]) == "string" and pen["lineStyle"] ~= "" then
      state.penLineStyle = pen["lineStyle"]
    end
    if type(pen["filled"]) == "boolean" then
      state.penFill = pen["filled"]
    end
  end

  local okLineStyle, lsVal = pcall(app.getActionState, "tool-pen-line-style")
  if okLineStyle and type(lsVal) == "string" and lsVal ~= "" then
    state.penLineStyle = lsVal
  end

  local okHl, hl = pcall(app.getToolInfo, "highlighter")
  if okHl and type(hl) == "table" then
    if type(hl["color"]) == "number" then state.highlighterColor = math.floor(hl["color"]) end
    if type(hl["size"]) == "table" and hl["size"]["name"] then
      state.highlighterSize = tostring(hl["size"]["name"])
    elseif type(hl["size"]) == "string" then
      state.highlighterSize = hl["size"]
    end
    if type(hl["filled"]) == "boolean" then
      state.highlighterFill = hl["filled"]
    end
  end

  local okEr, er = pcall(app.getToolInfo, "eraser")
  if okEr and type(er) == "table" then
    if er["type"] then state.eraserType = tostring(er["type"]) end
    if type(er["size"]) == "table" and er["size"]["name"] then
      state.eraserSize = tostring(er["size"]["name"])
    elseif type(er["size"]) == "string" then
      state.eraserSize = er["size"]
    end
  end

  -- Query live GTK action toggle states so active-state badges & ruler-aware touch lock stay 100% accurate
  local okFill, fillVal = pcall(app.getActionState, "tool-fill")
  if okFill and type(fillVal) == "boolean" then
    state.fillActive = fillVal
  end
  local okPenFill, pfVal = pcall(app.getActionState, "tool-pen-fill")
  if okPenFill and type(pfVal) == "boolean" then
    state.penFill = pfVal
  end
  local okHlFill, hfVal = pcall(app.getActionState, "tool-highlighter-fill")
  if okHlFill and type(hfVal) == "boolean" then
    state.highlighterFill = hfVal
  end

  state.setsquare = readBoolAction("setsquare")
  state.compass = readBoolAction("compass")
  state.gridSnap = readBoolAction("grid-snapping")
  state.rotSnap = readBoolAction("rotation-snapping")
  state.fullscreen = readBoolAction("fullscreen")
  state.sidebarVisible = readBoolAction("show-sidebar")

  local okZ, z = pcall(app.getZoom)
  if okZ and type(z) == "number" then
    state.zoom = z
  end

  local okDoc, doc = pcall(app.getDocumentStructure)
  if okDoc and type(doc) == "table" then
    if type(doc["currentPage"]) == "number" then state.page = math.floor(doc["currentPage"]) end
    if type(doc["xoppFilename"]) == "string" then state.xoppFilename = doc["xoppFilename"] end
    if type(doc["pages"]) == "table" then
      state.pageCount = #doc["pages"]
      local curPage = doc["pages"][state.page]
      if type(curPage) == "table" and curPage["pageTypeFormat"] then
        state.pageBg = tostring(curPage["pageTypeFormat"])
      end
    end
  end

  return state
end

function writeStateAck(nonce, ok, errMsg)
  initPaths()
  local st = readActiveState()
  local payload = string.format(
    '{"nonce":"%s","ok":%s,"error":"%s","tool":"%s","color":%d,"penColor":%d,"penSize":"%s","penLineStyle":"%s","penFill":%s,"highlighterColor":%d,"highlighterSize":"%s","highlighterFill":%s,"fillActive":%s,"eraserType":"%s","eraserSize":"%s","drawingType":"%s","setsquare":%s,"compass":%s,"gridSnap":%s,"rotSnap":%s,"fullscreen":%s,"sidebarVisible":%s,"zoom":%.4f,"page":%d,"pageCount":%d,"pageBg":"%s","xoppFilename":"%s","savedPath":"%s"}',
    jsonEscape(nonce),
    ok and "true" or "false",
    jsonEscape(errMsg),
    jsonEscape(st.tool),
    st.color,
    st.penColor,
    jsonEscape(st.penSize),
    jsonEscape(st.penLineStyle),
    st.penFill and "true" or "false",
    st.highlighterColor,
    jsonEscape(st.highlighterSize),
    st.highlighterFill and "true" or "false",
    st.fillActive and "true" or "false",
    jsonEscape(st.eraserType),
    jsonEscape(st.eraserSize),
    jsonEscape(st.drawingType),
    st.setsquare and "true" or "false",
    st.compass and "true" or "false",
    st.gridSnap and "true" or "false",
    st.rotSnap and "true" or "false",
    st.fullscreen and "true" or "false",
    st.sidebarVisible and "true" or "false",
    st.zoom,
    st.page,
    st.pageCount,
    jsonEscape(st.pageBg),
    jsonEscape(st.xoppFilename),
    jsonEscape(LAST_SAVED_PATH)
  )

  local f = io.open(ACK_TMP, "w")
  if f then
    f:write(payload)
    f:close()
    local renamed = pcall(app.glib_rename, ACK_TMP, ACK_FILE)
    if not renamed then
      os.remove(ACK_FILE)
      os.rename(ACK_TMP, ACK_FILE)
    end
  end
end

local function clearDrawingTypes()
  local drawActions = {
    "tool-draw-shape-recognizer",
    "tool-draw-rectangle",
    "tool-draw-ellipse",
    "tool-draw-arrow",
    "tool-draw-double-arrow",
    "tool-draw-coordinate-system",
    "tool-draw-line",
    "tool-draw-spline"
  }
  for _, act in ipairs(drawActions) do
    local ok, cur = pcall(app.getActionState, act)
    if ok and cur == true then
      pcall(app.changeActionState, act, false)
    end
  end
end

local function enableDrawingType(actionName)
  app.changeActionState("select-tool", app.C.Tool_pen)
  -- Force transition cleanly: if already active, toggle it off cleanly? Or re-activate?
  -- For shape recognizer / line / rect / etc., toggling off when already ON lets users turn the mode back OFF!
  local okCur, cur = pcall(app.getActionState, actionName)
  if okCur and cur == true then
    pcall(app.changeActionState, actionName, false)
  else
    app.changeActionState(actionName, true)
  end
end

local function mapSize(name)
  if name == "very_fine" or name == "veryThin" then return app.C.ToolSize_veryThin end
  if name == "fine" or name == "thin" then return app.C.ToolSize_thin end
  if name == "medium" then return app.C.ToolSize_medium end
  if name == "thick" then return app.C.ToolSize_thick end
  if name == "very_thick" or name == "veryThick" then return app.C.ToolSize_veryThick end
  return app.C.ToolSize_medium
end

local function normalizeLineStyle(name)
  if name == "solid" or name == "plain" or name == "" or name == nil then return "plain" end
  if name == "dash" or name == "dashed" then return "dash" end
  if name == "dashdot" or name == "dash_dot" or name == "dash-dot" then return "dashdot" end
  if name == "dot" or name == "dotted" then return "dot" end
  return "plain"
end

local function applyColor(toolName, colorNum)
  -- Set both tool-specific color AND active GTK tool-color state so color switching never silently sticks
  pcall(app.changeToolColor, { color = colorNum, tool = toolName, selection = true })
  pcall(app.changeActionState, "tool-color", colorNum)
end

local function toggleBooleanAction(actionName)
  local okCur, cur = pcall(app.getActionState, actionName)
  if okCur and type(cur) == "boolean" then
    app.changeActionState(actionName, not cur)
    return not cur
  else
    app.activateAction(actionName)
    return true
  end
end

local function toggleRealFill(toolConst, toolSpecificFillAction)
  app.changeActionState("select-tool", toolConst)
  -- Xournal++ 1.3.8: read the tool-specific fill state first so switching between Pen and Highlighter
  -- never reads stale active-tool fill state, then update BOTH "tool-fill" (Control::setFill) and
  -- the tool-specific action so toolbar indicator, strokes, and state all stay 100% in sync!
  local okSpec, curSpec = pcall(app.getActionState, toolSpecificFillAction)
  local okFill, curFill = pcall(app.getActionState, "tool-fill")
  local current = false
  if okSpec and type(curSpec) == "boolean" then
    current = curSpec
  elseif okFill and type(curFill) == "boolean" then
    current = curFill
  end
  local nextVal = not current
  pcall(app.changeActionState, "tool-fill", nextVal)
  pcall(app.changeActionState, toolSpecificFillAction, nextVal)
  return nextVal
end

local function extractStem(filePath)
  if not filePath or filePath == "" then return "" end
  local base = filePath:match("([^\\/]+)$") or filePath
  local stem = base:gsub("%.%w+$", "")
  return stem
end

local function dispatch(cmd, arg1, arg2)
  LAST_SAVED_PATH = ""

  if cmd == "pen" then
    app.changeActionState("select-tool", app.C.Tool_pen)
    clearDrawingTypes()
    return true
  elseif cmd == "pen_color" then
    local col = tonumber(arg1)
    if not col then return false, "invalid color" end
    app.changeActionState("select-tool", app.C.Tool_pen)
    applyColor("pen", col)
    return true
  elseif cmd == "pen_size" then
    local sz = mapSize(arg1)
    app.changeActionState("select-tool", app.C.Tool_pen)
    app.changeActionState("tool-pen-size", sz)
    pcall(app.changeActionState, "tool-size", sz)
    return true
  elseif cmd == "pen_line_style" then
    app.changeActionState("select-tool", app.C.Tool_pen)
    local stName = normalizeLineStyle(arg1)
    -- Apply via real Xournal++ Action::TOOL_PEN_LINE_STYLE ("plain", "dash", "dashdot", "dot")
    local okSt, errSt = pcall(app.changeActionState, "tool-pen-line-style", stName)
    if not okSt then
      return false, tostring(errSt)
    end
    return true
  elseif cmd == "toggle_pen_fill" then
    toggleRealFill(app.C.Tool_pen, "tool-pen-fill")
    return true

  elseif cmd == "highlighter" then
    app.changeActionState("select-tool", app.C.Tool_highlighter)
    if arg1 and arg1 ~= "" then
      local col = tonumber(arg1)
      if col then applyColor("highlighter", col) end
    end
    return true
  elseif cmd == "highlighter_size" then
    local sz = mapSize(arg1)
    app.changeActionState("select-tool", app.C.Tool_highlighter)
    app.changeActionState("tool-highlighter-size", sz)
    pcall(app.changeActionState, "tool-size", sz)
    return true
  elseif cmd == "toggle_highlighter_fill" then
    toggleRealFill(app.C.Tool_highlighter, "tool-highlighter-fill")
    return true

  elseif cmd == "laser_pen" then
    local laserConst = app.C.Tool_laserPointerPen or app.C.Tool_pen
    app.changeActionState("select-tool", laserConst)
    return true
  elseif cmd == "image" then
    local imgConst = app.C.Tool_image or app.C.Tool_selectObject
    app.changeActionState("select-tool", imgConst)
    return true
  elseif cmd == "select_pdf_text" then
    local pdfTxt = app.C.Tool_selectPdfTextLinear or app.C.Tool_selectRect
    app.changeActionState("select-tool", pdfTxt)
    return true

  elseif cmd == "eraser" then
    app.changeActionState("select-tool", app.C.Tool_eraser)
    return true
  elseif cmd == "eraser_mode" then
    app.changeActionState("select-tool", app.C.Tool_eraser)
    if arg1 == "default" or arg1 == "standard" then
      app.changeActionState("tool-eraser-type", app.C.EraserType_default)
    elseif arg1 == "whiteout" then
      app.changeActionState("tool-eraser-type", app.C.EraserType_whiteout)
    elseif arg1 == "delete_stroke" or arg1 == "deleteStroke" then
      app.changeActionState("tool-eraser-type", app.C.EraserType_deleteStroke)
    end
    return true
  elseif cmd == "eraser_size" then
    local sz = mapSize(arg1)
    app.changeActionState("select-tool", app.C.Tool_eraser)
    app.changeActionState("tool-eraser-size", sz)
    pcall(app.changeActionState, "tool-size", sz)
    return true

  elseif cmd == "draw_line" then
    enableDrawingType("tool-draw-line")
    return true
  elseif cmd == "draw_rect" then
    enableDrawingType("tool-draw-rectangle")
    return true
  elseif cmd == "draw_ellipse" then
    enableDrawingType("tool-draw-ellipse")
    return true
  elseif cmd == "draw_arrow" then
    enableDrawingType("tool-draw-arrow")
    return true
  elseif cmd == "draw_double_arrow" then
    enableDrawingType("tool-draw-double-arrow")
    return true
  elseif cmd == "draw_spline" then
    enableDrawingType("tool-draw-spline")
    return true
  elseif cmd == "draw_coords" then
    enableDrawingType("tool-draw-coordinate-system")
    return true
  elseif cmd == "draw_shape_rec" then
    enableDrawingType("tool-draw-shape-recognizer")
    return true
  elseif cmd == "setsquare" then
    toggleBooleanAction("setsquare")
    return true
  elseif cmd == "compass" then
    toggleBooleanAction("compass")
    return true
  elseif cmd == "toggle_grid_snap" then
    toggleBooleanAction("grid-snapping")
    return true
  elseif cmd == "toggle_rot_snap" then
    toggleBooleanAction("rotation-snapping")
    return true

  elseif cmd == "select_rect" then
    app.changeActionState("select-tool", app.C.Tool_selectRect)
    return true
  elseif cmd == "select_lasso" then
    app.changeActionState("select-tool", app.C.Tool_selectRegion)
    return true
  elseif cmd == "select_object" then
    app.changeActionState("select-tool", app.C.Tool_selectObject)
    return true
  elseif cmd == "select_all" then
    app.activateAction("select-all")
    return true
  elseif cmd == "vertical_space" then
    app.changeActionState("select-tool", app.C.Tool_verticalSpace)
    return true
  elseif cmd == "hand" then
    app.changeActionState("select-tool", app.C.Tool_hand)
    return true

  elseif cmd == "text" then
    app.changeActionState("select-tool", app.C.Tool_text)
    if arg1 and arg1 ~= "" then
      local col = tonumber(arg1)
      if col then applyColor("text", col) end
    end
    return true
  elseif cmd == "latex" then
    app.activateAction("tex")
    return true

  elseif cmd == "undo" then
    app.activateAction("undo")
    return true
  elseif cmd == "redo" then
    app.activateAction("redo")
    return true
  elseif cmd == "cut" then
    app.activateAction("cut")
    return true
  elseif cmd == "copy" then
    app.activateAction("copy")
    return true
  elseif cmd == "paste" then
    app.activateAction("paste")
    return true
  elseif cmd == "delete_selection" then
    app.activateAction("delete")
    return true
  elseif cmd == "save" then
    app.activateAction("save")
    return true
  elseif cmd == "silent_save" then
    -- 100% Silent, Zero-Dialog Auto-Save for Gemini AI Helper Pipeline:
    -- 1) If the document already has a .xopp path, save it silently in place (no Save As dialog!) and let
    --    GeminiHelperService Step 2 convert it cleanly via official CLI `xournalpp --create-pdf` (zero file race!).
    -- 2) If untitled (no .xopp path yet), silently export full-background PDF via app.export so zero dialogs pop up.
    local targetDir = (arg1 and arg1 ~= "") and arg1 or ""
    local fallbackStem = (arg2 and arg2 ~= "") and arg2 or ("Note_" .. os.date("%Y-%m-%d_%H-%M-%S"))
    local xoppName = ""
    local okDoc, doc = pcall(app.getDocumentStructure)
    if okDoc and type(doc) == "table" and type(doc["xoppFilename"]) == "string" then
      xoppName = doc["xoppFilename"]
    end

    if xoppName ~= "" then
      pcall(app.activateAction, "save")
      LAST_SAVED_PATH = xoppName
      return true
    end

    if targetDir ~= "" and type(app.export) == "function" then
      local sep = (targetDir:sub(-1) == "\\" or targetDir:sub(-1) == "/") and "" or "\\"
      local outPdf = targetDir .. sep .. fallbackStem .. ".pdf"
      local okExp, expErr = pcall(app.export, { outputFile = outPdf, background = "all" })
      if okExp then
        LAST_SAVED_PATH = outPdf
        return true
      else
        return false, tostring(expErr)
      end
    end

    return false, "untitled document and no export folder"
  elseif cmd == "export_pdf_silent" then
    -- Fallback silent full-background PDF export into targetDir\stem.pdf if CLI export is unavailable
    local targetDir = (arg1 and arg1 ~= "") and arg1 or ""
    local fallbackStem = (arg2 and arg2 ~= "") and arg2 or ("Note_" .. os.date("%Y-%m-%d_%H-%M-%S"))
    if targetDir == "" or type(app.export) ~= "function" then
      return false, "missing export folder or app.export"
    end
    local xoppName = ""
    local okDoc, doc = pcall(app.getDocumentStructure)
    if okDoc and type(doc) == "table" and type(doc["xoppFilename"]) == "string" then
      xoppName = doc["xoppFilename"]
    end
    local stem = extractStem(xoppName)
    if stem == "" then stem = fallbackStem end
    local sep = (targetDir:sub(-1) == "\\" or targetDir:sub(-1) == "/") and "" or "\\"
    local outPdf = targetDir .. sep .. stem .. ".pdf"
    local okExp, expErr = pcall(app.export, { outputFile = outPdf, background = "all" })
    if okExp then
      LAST_SAVED_PATH = outPdf
      return true
    end
    return false, tostring(expErr)
  elseif cmd == "export_pdf" then
    app.activateAction("export-as-pdf")
    return true
  elseif cmd == "toggle_fullscreen" then
    toggleBooleanAction("fullscreen")
    return true

  elseif cmd == "page_prev" then
    app.activateAction("goto-previous")
    return true
  elseif cmd == "page_next" then
    app.activateAction("goto-next")
    return true
  elseif cmd == "page_new_after" then
    app.activateAction("new-page-after")
    return true
  elseif cmd == "page_new_before" then
    app.activateAction("new-page-before")
    return true
  elseif cmd == "page_duplicate" then
    app.activateAction("duplicate-page")
    return true
  elseif cmd == "page_move_up" then
    app.activateAction("move-page-towards-beginning")
    return true
  elseif cmd == "page_move_down" then
    app.activateAction("move-page-towards-end")
    return true
  elseif cmd == "page_delete" then
    app.activateAction("delete-page")
    return true
  elseif cmd == "layer_new" then
    app.activateAction("layer-new-above-current")
    return true
  elseif cmd == "layer_next" then
    app.activateAction("layer-goto-next")
    return true
  elseif cmd == "layer_prev" then
    app.activateAction("layer-goto-previous")
    return true
  elseif cmd == "toggle_sidebar" then
    toggleBooleanAction("show-sidebar")
    return true
  elseif cmd == "page_bg" then
    if arg1 and arg1 ~= "" then
      local bg = arg1 == "isograph" and "isodotted" or arg1
      app.changeCurrentPageBackground(bg)
      return true
    end
    return false, "missing bg type"

  elseif cmd == "zoom_fit" then
    pcall(app.changeActionState, "zoom-fit", false)
    app.changeActionState("zoom-fit", true)
    pcall(app.changeActionState, "zoom-fit", false)
    return true
  elseif cmd == "zoom_100" then
    pcall(app.changeActionState, "zoom-fit", false)
    app.activateAction("zoom-100")
    return true
  elseif cmd == "zoom_in" then
    pcall(app.changeActionState, "zoom-fit", false)
    app.activateAction("zoom-in")
    return true
  elseif cmd == "zoom_out" then
    pcall(app.changeActionState, "zoom-fit", false)
    app.activateAction("zoom-out")
    return true
  elseif cmd == "restore_viewport" then
    pcall(app.changeActionState, "zoom-fit", false)
    local targetZoom = tonumber(arg1)
    local targetPage = tonumber(arg2)
    if targetPage and targetPage >= 1 then
      local okDoc, doc = pcall(app.getDocumentStructure)
      if okDoc and type(doc) == "table" and type(doc["currentPage"]) == "number" then
        if math.floor(doc["currentPage"]) ~= math.floor(targetPage) then
          pcall(app.scrollToPage, math.floor(targetPage), false)
        end
      end
    end
    if targetZoom and targetZoom > 0.05 and targetZoom < 25.0 then
      local okZ, curZ = pcall(app.getZoom)
      if okZ and type(curZ) == "number" and math.abs(curZ - targetZoom) > 0.015 then
        pcall(app.setZoom, targetZoom)
      end
    end
    return true
  elseif cmd == "sync" then
    return true
  end

  return false, "unknown command: " .. tostring(cmd)
end

function executeCommand()
  initPaths()
  local f = io.open(CMD_FILE, "r")
  if not f then
    writeStateAck("missing", false, "cmd file not found")
    return
  end
  local line = f:read("*l") or ""
  f:close()

  local parts = {}
  for token in string.gmatch(line .. "|", "(.-)|") do
    table.insert(parts, token)
  end
  local nonce = parts[1] or "0"
  local cmd = parts[2] or ""
  local arg1 = parts[3] or ""
  local arg2 = parts[4] or ""

  local okCall, resOk, errMsg = pcall(dispatch, cmd, arg1, arg2)
  if not okCall then
    writeStateAck(nonce, false, tostring(resOk))
  else
    writeStateAck(nonce, resOk == true, errMsg or "")
  end
end

function syncState()
  initPaths()
  writeStateAck("sync", true, "")
end
