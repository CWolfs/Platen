const state = {
  token: "",
  settings: null,
  presets: [],
  pages: [],
  selectedPageId: null,
  scanner: null,
  ocrAvailable: false,
  isScanning: false,
  scanProgress: null,
  activePresetId: "smart-document",
  source: "auto",
  exportFormat: "pdf",
  zoom: "fit",
  comparingRaw: false,
  cropMode: false,
  cropDraft: { x: 0.05, y: 0.05, width: 0.9, height: 0.9 },
  dragPageId: null,
  imageBlobUrls: new Map(),
  bootstrapped: false,
  editQueue: Promise.resolve(),
  viewerRequestSeq: 0,
  confirmAction: null
};

const el = (id) => document.getElementById(id);

async function fetchAuthImageUrl(cacheKey, apiPath) {
  const existing = state.imageBlobUrls.get(cacheKey);
  if (existing) {
    return existing;
  }

  const res = await fetch(apiPath, {
    headers: { "X-Platen-Token": state.token }
  });

  if (!res.ok) {
    throw new Error("Could not load page preview.");
  }

  const blob = await res.blob();
  const url = URL.createObjectURL(blob);
  state.imageBlobUrls.set(cacheKey, url);

  if (state.imageBlobUrls.size > 80) {
    const oldestKey = state.imageBlobUrls.keys().next().value;
    if (oldestKey) {
      URL.revokeObjectURL(state.imageBlobUrls.get(oldestKey));
      state.imageBlobUrls.delete(oldestKey);
    }
  }

  return url;
}

async function api(path, options = {}) {
  const headers = { ...(options.headers || {}) };
  if (state.token) {
    headers["X-Platen-Token"] = state.token;
  }

  if (options.body && typeof options.body === "object") {
    headers["Content-Type"] = "application/json";
    options.body = JSON.stringify(options.body);
  }

  const res = await fetch(path, { ...options, headers });
  const data = await res.json().catch(() => ({}));

  if (!res.ok) {
    throw new Error(data.error || `Request failed (${res.status}).`);
  }

  return data;
}

function showToast(message, { isError = false, actions = [] } = {}) {
  const stack = el("toastStack");
  const node = document.createElement("div");
  node.className = isError ? "toast error" : "toast";

  const msg = document.createElement("div");
  msg.textContent = message;
  node.appendChild(msg);

  if (actions.length > 0) {
    const row = document.createElement("div");
    row.className = "toast-actions";

    for (const act of actions) {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = "btn btn-secondary btn-tiny";
      btn.textContent = act.label;
      btn.onclick = () => {
        act.onClick();
        node.remove();
      };
      row.appendChild(btn);
    }

    node.appendChild(row);
  }

  stack.appendChild(node);
  setTimeout(() => node.remove(), actions.length > 0 ? 9000 : 4200);
}

function formatBytes(bytes) {
  if (bytes < 1024) {
    return `${bytes} B`;
  }

  if (bytes < 1024 * 1024) {
    return `${(bytes / 1024).toFixed(0)} KB`;
  }

  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function applyTheme(theme, persist = false) {
  const resolved = theme === "day" ? "day" : "night";
  document.documentElement.setAttribute("data-theme", resolved);
  el("themeNightBtn").classList.toggle("active", resolved === "night");
  el("themeDayBtn").classList.toggle("active", resolved === "day");

  if (persist && state.settings) {
    state.settings.theme = resolved;
    api("/api/settings", { method: "PUT", body: { theme: resolved } }).catch(() => {});
  }
}

function getSelectedPage() {
  return state.pages.find((p) => p.id === state.selectedPageId) || null;
}

function getActivePreset() {
  return state.presets.find((p) => p.id === state.activePresetId) || state.presets[0] || null;
}

function renderScannerStatus() {
  const s = state.scanner;
  const dot = el("statusDot");
  const label = el("statusLabel");
  const adfBadge = el("adfBadge");
  const inkBox = el("inkMeters");
  const clearBtn = el("clearJobsBtn");
  const reconBtn = el("reconnectBtn");

  if (!s || !s.connected) {
    const isInitialConnecting = s?.errorMessage === "Connecting to scanner";
    dot.className = isInitialConnecting ? "status-dot busy" : "status-dot offline";
    label.textContent = isInitialConnecting
      ? "Connecting"
      : (s?.host ? `Offline (${s.host})` : "Scanner offline");
    adfBadge.classList.add("hidden");
    inkBox.classList.add("hidden");
    clearBtn.classList.add("hidden");
    reconBtn.classList.toggle("hidden", isInitialConnecting);
    return;
  }

  reconBtn.classList.add("hidden");
  const activeJobs = s.status?.activeJobs || [];
  const hasStuck = activeJobs.length > 0 && !state.isScanning;
  const adfLoaded = Boolean(s.status?.isAdfLoaded);

  if (state.isScanning || hasStuck) {
    dot.className = "status-dot busy";
  } else {
    dot.className = "status-dot online";
  }

  label.textContent = s.displayName || "HP ENVY 7640";

  const net = s.networkSignal;
  const weakWifi = Boolean(net && !net.isWired && net.rssiDbm !== 0 && net.rssiDbm <= -80);

  if (net) {
    el("scannerStatusBtn").title = net.isWired
      ? `${s.host} · Ethernet (click to refresh)`
      : `${s.host} · Wi-Fi ${net.rssiDbm} dBm, ch ${net.channel} (click to refresh)`;
  }

  if (hasStuck) {
    adfBadge.textContent = "Scanner busy";
    adfBadge.className = "inline-badge warn";
    clearBtn.classList.remove("hidden");
  } else if (adfLoaded) {
    adfBadge.textContent = "Feeder loaded";
    adfBadge.className = "inline-badge adf";
    clearBtn.classList.add("hidden");
  } else if (weakWifi) {
    adfBadge.textContent = `Weak Wi-Fi (${net.rssiDbm} dBm)`;
    adfBadge.className = "inline-badge warn";
    clearBtn.classList.add("hidden");
  } else {
    adfBadge.classList.add("hidden");
    clearBtn.classList.add("hidden");
  }

  const inks = s.inkLevels || [];
  if (inks.length > 0) {
    inkBox.innerHTML = "";
    for (const ink of inks) {
      const item = document.createElement("div");
      item.className = "ink-item";
      item.title = `${ink.displayName}: ${ink.percentageRemaining}%`;

      const code = document.createElement("span");
      code.textContent = ink.labelCode === "K" ? "K" : "C";

      const bar = document.createElement("span");
      bar.className = "ink-bar";

      const fill = document.createElement("span");
      const cls = ink.percentageRemaining <= 15 ? "low" : (ink.labelCode === "K" ? "k" : "cmy");
      fill.className = `ink-fill ${cls}`;
      fill.style.width = `${Math.max(0, Math.min(100, ink.percentageRemaining))}%`;

      bar.appendChild(fill);
      item.appendChild(code);
      item.appendChild(bar);
      inkBox.appendChild(item);
    }
    inkBox.classList.remove("hidden");
  } else {
    inkBox.classList.add("hidden");
  }
}

function renderPresets() {
  const list = el("presetList");
  list.innerHTML = "";

  for (const preset of state.presets) {
    const row = document.createElement("div");
    row.className = `preset-row${preset.id === state.activePresetId ? " active" : ""}`;
    row.onclick = () => selectPreset(preset.id);

    const colourText = preset.colourMode === "colour" ? "Colour" : "Greyscale";
    const srcText = preset.source === "feeder" ? "Feeder" : preset.source === "platen" ? "Flatbed" : "Auto";

    const info = document.createElement("div");
    info.className = "preset-info";
    info.innerHTML = `<div class="preset-name"></div><div class="preset-meta">${srcText} · ${preset.dpi} DPI · ${colourText}</div>`;
    info.querySelector(".preset-name").textContent = preset.name;
    row.appendChild(info);

    if (!preset.isBuiltIn) {
      const del = document.createElement("button");
      del.type = "button";
      del.className = "preset-del";
      del.textContent = "×";
      del.title = "Delete preset";
      del.onclick = async (ev) => {
        ev.stopPropagation();
        await deletePreset(preset.id);
      };
      row.appendChild(del);
    }

    list.appendChild(row);
  }
}

function selectPreset(presetId) {
  const preset = state.presets.find((p) => p.id === presetId);
  if (!preset) {
    return;
  }

  state.activePresetId = preset.id;
  setScanSource(preset.source);
  el("dpiSelect").value = String(preset.dpi);
  el("colourSelect").value = preset.colourMode;
  el("paperSizeSelect").value = preset.paperSize;
  el("scanCleanupSelect").value = preset.cleanupMode;
  el("autoCropCheck").checked = Boolean(preset.autoCrop);
  el("autoDeskewCheck").checked = Boolean(preset.autoDeskew);

  setExportFormat(preset.exportFormat);
  el("exportQualitySelect").value = preset.quality;
  el("searchableOcrCheck").checked = Boolean(preset.searchableOcr);

  renderPresets();
  api("/api/settings", { method: "PUT", body: { activePresetId: preset.id } }).catch(() => {});
}

function setScanSource(source) {
  state.source = source;
  for (const btn of el("sourceSegment").querySelectorAll(".seg-btn")) {
    btn.classList.toggle("active", btn.dataset.source === source);
  }
}

function setExportFormat(format) {
  state.exportFormat = format;
  for (const btn of el("exportFormatSegment").querySelectorAll(".seg-btn")) {
    btn.classList.toggle("active", btn.dataset.format === format);
  }

  const label = format === "pdf" ? "Save PDF" : format === "png" ? "Save PNG" : "Save JPEG";
  el("quickSaveBtn").textContent = label;
  el("ocrCheckRow").classList.toggle("hidden", format !== "pdf");
}

function renderPages() {
  const count = state.pages.length;
  el("pagesHeading").textContent = count > 0 ? `Pages (${count})` : "Pages";

  const blankCount = state.pages.filter((p) => p.isBlank).length;
  el("removeBlanksBtn").classList.toggle("hidden", blankCount === 0);
  el("reversePagesBtn").classList.toggle("hidden", count < 2);
  el("clearPagesBtn").classList.toggle("hidden", count === 0);
  el("duplexBacksBtn").classList.toggle("hidden", count === 0);

  el("quickSaveBtn").disabled = count === 0;
  el("saveAsBtn").disabled = count === 0;
  el("suggestTitleBtn").disabled = count === 0 || !state.ocrAvailable;

  if (count > 0 && !state.pages.some((p) => p.id === state.selectedPageId)) {
    state.selectedPageId = state.pages[0].id;
  } else if (count === 0) {
    state.selectedPageId = null;
  }

  const strip = el("pageStrip");
  strip.innerHTML = "";

  state.pages.forEach((page, idx) => {
    const card = document.createElement("div");
    card.className = `thumb-card${page.id === state.selectedPageId ? " active" : ""}`;
    card.draggable = true;
    card.dataset.pageId = page.id;

    card.onclick = () => {
      state.selectedPageId = page.id;
      state.cropMode = false;
      renderPages();
      renderViewer();
      renderCleanupControls();
    };

    card.ondragstart = () => {
      state.dragPageId = page.id;
    };

    card.ondragover = (ev) => {
      ev.preventDefault();
      card.classList.add("drag-over");
    };

    card.ondragleave = () => card.classList.remove("drag-over");

    card.ondrop = async (ev) => {
      ev.preventDefault();
      card.classList.remove("drag-over");
      if (!state.dragPageId || state.dragPageId === page.id) {
        return;
      }

      const ids = state.pages.map((p) => p.id);
      const fromIdx = ids.indexOf(state.dragPageId);
      const toIdx = ids.indexOf(page.id);
      if (fromIdx < 0 || toIdx < 0) {
        return;
      }

      ids.splice(fromIdx, 1);
      ids.splice(toIdx, 0, state.dragPageId);
      state.dragPageId = null;

      const data = await api("/api/pages/reorder", { method: "POST", body: { orderedIds: ids } });
      state.pages = data.pages;
      renderPages();
    };

    const imgWrap = document.createElement("div");
    imgWrap.className = "thumb-img-wrap";
    const img = document.createElement("img");
    img.alt = `Page ${idx + 1}`;
    const thumbKey = `thumb:${page.id}:v${page.version}`;
    fetchAuthImageUrl(thumbKey, `/api/pages/${page.id}/thumb?v=${page.version}`)
      .then((blobUrl) => { img.src = blobUrl; })
      .catch(() => {});
    imgWrap.appendChild(img);
    card.appendChild(imgWrap);

    const meta = document.createElement("div");
    meta.className = "thumb-meta";
    const blankHtml = page.isBlank ? `<span class="thumb-tag blank">Blank</span>` : "";
    meta.innerHTML = `<span>Page ${idx + 1}</span><span class="thumb-badges">${blankHtml}<span class="thumb-tag">${page.sourceLabel}</span></span>`;
    card.appendChild(meta);

    const rem = document.createElement("button");
    rem.type = "button";
    rem.className = "thumb-remove";
    rem.textContent = "×";
    rem.title = "Delete page";
    rem.onclick = async (ev) => {
      ev.stopPropagation();
      await deletePage(page.id);
    };
    card.appendChild(rem);

    strip.appendChild(card);
  });

  const addTile = document.createElement("button");
  addTile.type = "button";
  addTile.className = "add-page-tile";
  addTile.textContent = "+ Scan page";
  addTile.onclick = () => triggerScan(false);
  strip.appendChild(addTile);

  renderViewer();
  renderCleanupControls();
}

function renderViewer() {
  const page = getSelectedPage();
  el("emptyStage").classList.toggle("hidden", Boolean(page));
  el("viewerStage").classList.toggle("hidden", !page);

  if (!page) {
    return;
  }

  const img = el("pageImage");
  const isOrig = state.comparingRaw || state.cropMode;
  const origQuery = isOrig ? "&orig=1" : "";
  const imgKey = `img:${page.id}:v${page.version}:${isOrig ? "orig" : "edit"}`;
  const reqSeq = ++state.viewerRequestSeq;

  fetchAuthImageUrl(imgKey, `/api/pages/${page.id}/image?v=${page.version}${origQuery}`)
    .then((blobUrl) => {
      if (state.viewerRequestSeq === reqSeq) {
        img.src = blobUrl;
      }
    })
    .catch(() => {});

  applyZoomStyle();
  el("cropOverlay").classList.toggle("hidden", !state.cropMode);
  el("cropBar").classList.toggle("hidden", !state.cropMode);
  el("viewerBar").classList.toggle("hidden", state.cropMode);

  if (state.cropMode) {
    renderCropBox();
  }
}

function applyZoomStyle() {
  const img = el("pageImage");
  const viewport = el("sheetViewport");

  if (state.zoom === "fit") {
    const maxH = Math.max(240, viewport.clientHeight - 96);
    const maxW = Math.max(240, viewport.clientWidth - 64);
    img.style.maxHeight = `${maxH}px`;
    img.style.maxWidth = `${maxW}px`;
    img.style.width = "auto";
    el("zoomFitBtn").textContent = "Fit";
    return;
  }

  img.style.maxHeight = "none";
  img.style.maxWidth = "none";
  img.style.width = `${Math.round(680 * state.zoom)}px`;
  el("zoomFitBtn").textContent = `${Math.round(state.zoom * 100)}%`;
}

function renderCleanupControls() {
  const page = getSelectedPage();
  const disabled = !page;

  for (const btn of el("cleanupModeGrid").querySelectorAll(".mode-btn")) {
    btn.disabled = disabled;
    btn.classList.toggle("active", Boolean(page && page.edit.cleanupMode === btn.dataset.mode));
  }

  const sliders = [
    ["deskewSlider", "deskewVal", page ? page.edit.deskewDegrees : 0, (v) => `${Number(v).toFixed(2)}°`],
    ["brightnessSlider", "brightnessVal", page ? page.edit.brightness : 0, (v) => String(v)],
    ["contrastSlider", "contrastVal", page ? page.edit.contrast : 0, (v) => String(v)],
    ["sharpnessSlider", "sharpnessVal", page ? page.edit.sharpness : 0, (v) => String(v)]
  ];

  for (const [sliderId, valId, value, fmt] of sliders) {
    const s = el(sliderId);
    s.disabled = disabled;
    s.value = String(value);
    el(valId).textContent = fmt(value);
  }

  for (const id of [
    "applyAllCleanupBtn", "resetEditsBtn", "toolRotateLeft", "toolRotateRight",
    "toolAutoCrop", "toolAutoDeskew", "toolAutoOrient", "toolCropBox",
    "toolSplitItems", "toolSplitSpread"
  ]) {
    el(id).disabled = disabled;
  }
}

function renderCropBox() {
  const box = el("cropBox");
  const r = state.cropDraft;
  box.style.left = `${r.x * 100}%`;
  box.style.top = `${r.y * 100}%`;
  box.style.width = `${r.width * 100}%`;
  box.style.height = `${r.height * 100}%`;
}

function initCropInteractions() {
  const box = el("cropBox");
  const overlay = el("cropOverlay");
  let dragKind = null;
  let startX = 0;
  let startY = 0;
  let startRect = null;

  box.addEventListener("mousedown", (ev) => {
    ev.preventDefault();
    dragKind = ev.target.dataset.handle || "move";
    startX = ev.clientX;
    startY = ev.clientY;
    startRect = { ...state.cropDraft };
  });

  window.addEventListener("mousemove", (ev) => {
    if (!dragKind || !startRect) {
      return;
    }

    const bounds = overlay.getBoundingClientRect();
    if (bounds.width <= 0 || bounds.height <= 0) {
      return;
    }

    const dx = (ev.clientX - startX) / bounds.width;
    const dy = (ev.clientY - startY) / bounds.height;
    let { x, y, width, height } = startRect;

    if (dragKind === "move") {
      x = Math.max(0, Math.min(1 - width, x + dx));
      y = Math.max(0, Math.min(1 - height, y + dy));
    } else {
      if (dragKind.includes("w")) {
        const nx = Math.max(0, Math.min(x + width - 0.06, x + dx));
        width = width + (x - nx);
        x = nx;
      }
      if (dragKind.includes("e")) {
        width = Math.max(0.06, Math.min(1 - x, width + dx));
      }
      if (dragKind.includes("n")) {
        const ny = Math.max(0, Math.min(y + height - 0.06, y + dy));
        height = height + (y - ny);
        y = ny;
      }
      if (dragKind.includes("s")) {
        height = Math.max(0.06, Math.min(1 - y, height + dy));
      }
    }

    state.cropDraft = { x, y, width, height };
    renderCropBox();
  });

  window.addEventListener("mouseup", () => {
    dragKind = null;
    startRect = null;
  });
}

function updateCurrentPageEdit(patch) {
  const pageId = state.selectedPageId;
  if (!pageId) {
    return Promise.resolve();
  }

  state.editQueue = state.editQueue
    .catch(() => {})
    .then(async () => {
      const current = state.pages.find((p) => p.id === pageId);
      if (!current) {
        return;
      }

      const nextEdit = { ...current.edit, ...patch };
      const data = await api(`/api/pages/${pageId}/edit`, { method: "PUT", body: nextEdit });
      state.pages = data.pages;
      renderPages();
    })
    .catch((err) => showToast(err.message, { isError: true }));

  return state.editQueue;
}

async function runPageAction(action, successMessage) {
  const page = getSelectedPage();
  if (!page) {
    return;
  }

  try {
    const data = await api(`/api/pages/${page.id}/${action}`, { method: "POST" });
    if (data.pages) {
      state.pages = data.pages;
      renderPages();
    }
    if (successMessage) {
      showToast(typeof successMessage === "function" ? successMessage(data) : successMessage);
    }
  } catch (err) {
    showToast(err.message, { isError: true });
  }
}

async function deletePage(pageId) {
  const data = await api(`/api/pages/${pageId}`, { method: "DELETE" });
  state.pages = data.pages;
  renderPages();
}

async function triggerScan(isPreview = false, duplexBacks = false) {
  if (state.isScanning) {
    return;
  }

  const preset = getActivePreset();
  const payload = {
    source: isPreview ? "platen" : (duplexBacks ? "feeder" : state.source),
    dpi: isPreview ? 75 : Number(el("dpiSelect").value),
    colourMode: el("colourSelect").value,
    intent: isPreview ? "preview" : (preset?.intent || "document"),
    paperSize: isPreview ? "auto" : el("paperSizeSelect").value,
    customRegion: null,
    cleanupMode: isPreview ? "original" : el("scanCleanupSelect").value,
    autoCrop: isPreview ? false : el("autoCropCheck").checked,
    autoDeskew: isPreview ? false : el("autoDeskewCheck").checked,
    autoOrient: isPreview ? false : el("autoOrientCheck").checked,
    duplexBacksMode: duplexBacks,
    duplexFrontIds: duplexBacks ? state.pages.map((p) => p.id) : null
  };

  state.isScanning = true;
  el("scanBannerText").textContent = isPreview ? "Scanning flatbed preview" : "Scanning";
  el("scanBanner").classList.remove("hidden");
  renderScannerStatus();

  const pollTimer = setInterval(async () => {
    try {
      const s = await api("/api/scanner/status");
      if (s.scanProgress) {
        el("scanBannerText").textContent = s.scanProgress;
      }
    } catch {
      // Ignore transient poll errors during scan.
    }
  }, 350);

  const countBefore = state.pages.length;

  try {
    const data = await api("/api/scanner/scan", { method: "POST", body: payload });
    state.pages = data.pages;

    if (state.pages.length > 0 && !duplexBacks) {
      state.selectedPageId = state.pages[state.pages.length - 1].id;
    }

    renderPages();
    const n = data.addedCount;
    showToast(duplexBacks
      ? `Interleaved ${n} back page${n === 1 ? "" : "s"}.`
      : `Scanned ${n} page${n === 1 ? "" : "s"}.`);
  } catch (err) {
    try {
      const synced = await api("/api/pages");
      state.pages = synced.pages;
      const added = Math.max(0, state.pages.length - countBefore);
      if (added > 0) {
        state.selectedPageId = state.pages[state.pages.length - 1].id;
        renderPages();
        showToast(`${err.message} Kept ${added} completed page${added === 1 ? "" : "s"}.`, { isError: true });
      } else {
        renderPages();
        showToast(err.message, { isError: true });
      }
    } catch {
      showToast(err.message, { isError: true });
    }
  } finally {
    clearInterval(pollTimer);
    state.isScanning = false;
    el("scanBanner").classList.add("hidden");
    refreshScanner(false);
  }
}

async function exportDocument(promptSaveAs) {
  if (state.pages.length === 0 || state.isScanning) {
    return;
  }

  await state.editQueue.catch(() => {});

  const preset = getActivePreset();
  const btn = promptSaveAs ? el("saveAsBtn") : el("quickSaveBtn");
  const prevText = btn.textContent;
  btn.disabled = true;
  btn.textContent = "Saving...";

  try {
    const data = await api("/api/export", {
      method: "POST",
      body: {
        format: state.exportFormat,
        quality: el("exportQualitySelect").value,
        searchableOcr: el("searchableOcrCheck").checked,
        customTitle: el("docTitleInput").value.trim(),
        presetName: preset?.name || "Scan",
        promptSaveAs
      }
    });

    if (data.cancelled) {
      return;
    }

    const fileName = data.fileName;
    const exportId = data.exportId;
    const sizeText = formatBytes(data.totalBytes);
    const ocrText = data.ocrApplied ? ", searchable text" : "";

    showToast(`Saved ${fileName} (${sizeText}${ocrText}).`, {
      actions: [
        {
          label: "Open file",
          onClick: () => api("/api/os/open", { method: "POST", body: { exportId, revealInFolder: false } })
        },
        {
          label: "Show in folder",
          onClick: () => api("/api/os/open", { method: "POST", body: { exportId, revealInFolder: true } })
        }
      ]
    });
  } catch (err) {
    showToast(err.message, { isError: true });
  } finally {
    btn.disabled = state.pages.length === 0;
    btn.textContent = prevText;
  }
}

async function refreshScanner(force) {
  try {
    const data = await api(`/api/scanner/status${force ? "?refresh=1" : ""}`);
    state.scanner = data.scanner;
    renderScannerStatus();
  } catch {
    // Keep last state.
  }
}

async function deletePreset(id) {
  const data = await api(`/api/presets/${id}`, { method: "DELETE" });
  state.presets = data.presets;
  if (state.activePresetId === id && state.presets.length > 0) {
    selectPreset(state.presets[0].id);
  } else {
    renderPresets();
  }
}

function openConfirm(title, message, confirmLabel, onConfirm) {
  el("confirmModalTitle").textContent = title;
  el("confirmModalMessage").textContent = message;
  el("okConfirmModalBtn").textContent = confirmLabel;
  state.confirmAction = onConfirm;
  el("confirmModal").classList.remove("hidden");
}

function closeConfirm() {
  state.confirmAction = null;
  el("confirmModal").classList.add("hidden");
}

function isAnyModalOpen() {
  return !el("settingsModal").classList.contains("hidden") ||
    !el("presetModal").classList.contains("hidden") ||
    !el("confirmModal").classList.contains("hidden");
}

function wireEvents() {
  el("closeConfirmModalBtn").onclick = closeConfirm;
  el("cancelConfirmModalBtn").onclick = closeConfirm;
  el("confirmModal").onclick = (ev) => { if (ev.target === el("confirmModal")) closeConfirm(); };
  el("okConfirmModalBtn").onclick = async () => {
    const fn = state.confirmAction;
    closeConfirm();
    if (fn) {
      await fn();
    }
  };

  el("themeNightBtn").onclick = () => applyTheme("night", true);
  el("themeDayBtn").onclick = () => applyTheme("day", true);

  el("tabScanBtn").onclick = () => {
    el("tabScanBtn").classList.add("active");
    el("tabCleanupBtn").classList.remove("active");
    el("scanTabPane").classList.remove("hidden");
    el("cleanupTabPane").classList.add("hidden");
  };

  el("tabCleanupBtn").onclick = () => {
    el("tabCleanupBtn").classList.add("active");
    el("tabScanBtn").classList.remove("active");
    el("cleanupTabPane").classList.remove("hidden");
    el("scanTabPane").classList.add("hidden");
  };

  for (const btn of el("sourceSegment").querySelectorAll(".seg-btn")) {
    btn.onclick = () => setScanSource(btn.dataset.source);
  }

  for (const btn of el("exportFormatSegment").querySelectorAll(".seg-btn")) {
    btn.onclick = () => setExportFormat(btn.dataset.format);
  }

  el("scannerStatusBtn").onclick = () => refreshScanner(true);
  el("reconnectBtn").onclick = () => refreshScanner(true);
  el("clearJobsBtn").onclick = () => {
    const host = state.scanner?.host;
    const job = state.scanner?.status?.activeJobs?.[0];
    if (!host || !job?.jobUri) {
      return;
    }

    openConfirm(
      "Cancel scanner job?",
      `Cancel the active job on ${state.scanner.displayName || host}?`,
      "Cancel job",
      async () => {
        try {
          const data = await api("/api/scanner/clear-jobs", {
            method: "POST",
            body: { host, jobUri: job.jobUri }
          });
          state.scanner = data.scanner;
          renderScannerStatus();
          showToast(data.message);
        } catch (err) {
          showToast(err.message, { isError: true });
        }
      });
  };

  el("scanNowBtn").onclick = () => triggerScan(false, false);
  el("emptyScanBtn").onclick = () => triggerScan(false, false);
  el("previewScanBtn").onclick = () => triggerScan(true, false);
  el("emptyPreviewBtn").onclick = () => triggerScan(true, false);
  el("duplexBacksBtn").onclick = () => triggerScan(false, true);
  el("cancelScanBtn").onclick = () => api("/api/scanner/cancel", { method: "POST" }).catch(() => {});

  const doImport = async () => {
    try {
      const data = await api("/api/pages/import", { method: "POST" });
      if (data.added > 0) {
        state.pages = data.pages;
        state.selectedPageId = state.pages[state.pages.length - 1].id;
        renderPages();
        showToast(`Imported ${data.added} image${data.added === 1 ? "" : "s"}.`);
      }
    } catch (err) {
      const synced = await api("/api/pages").catch(() => null);
      if (synced?.pages) {
        state.pages = synced.pages;
        renderPages();
      }
      showToast(err.message, { isError: true });
    }
  };

  el("importFilesBtn").onclick = doImport;
  el("emptyImportBtn").onclick = doImport;

  el("quickSaveBtn").onclick = () => exportDocument(false);
  el("saveAsBtn").onclick = () => exportDocument(true);

  el("suggestTitleBtn").onclick = async () => {
    const page = getSelectedPage();
    if (!page) {
      return;
    }

    try {
      const data = await api(`/api/pages/${page.id}/ocr`, { method: "POST" });
      if (data.suggestedTitle) {
        el("docTitleInput").value = data.suggestedTitle;
        showToast(`Suggested "${data.suggestedTitle}".`);
      } else {
        showToast("No readable heading found on this page.");
      }
    } catch (err) {
      showToast(err.message, { isError: true });
    }
  };

  // Cleanup profile buttons
  for (const btn of el("cleanupModeGrid").querySelectorAll(".mode-btn")) {
    btn.onclick = () => updateCurrentPageEdit({ cleanupMode: btn.dataset.mode });
  }

  el("applyAllCleanupBtn").onclick = () => runPageAction("apply-all", "Applied cleanup settings to all pages.");
  el("resetEditsBtn").onclick = () => updateCurrentPageEdit({
    cleanupMode: "original",
    rotationDegrees: 0,
    deskewDegrees: 0,
    autoDeskewApplied: false,
    crop: null,
    brightness: 0,
    contrast: 0,
    sharpness: 0
  });

  const rotateBy = (delta) => {
    const page = getSelectedPage();
    if (!page) {
      return;
    }
    const next = ((page.edit.rotationDegrees + delta) % 360 + 360) % 360;
    updateCurrentPageEdit({ rotationDegrees: next });
  };

  el("toolRotateLeft").onclick = () => rotateBy(-90);
  el("toolRotateRight").onclick = () => rotateBy(90);
  el("barRotateLeft").onclick = () => rotateBy(-90);
  el("barRotateRight").onclick = () => rotateBy(90);

  el("toolAutoCrop").onclick = () => runPageAction("auto-crop", "Auto-cropped page.");
  el("toolAutoDeskew").onclick = () => runPageAction("auto-deskew", "Straightened page.");
  el("toolAutoOrient").onclick = () => runPageAction("auto-orient", "Checked page orientation.");
  el("toolSplitItems").onclick = () => runPageAction("split-items", (d) =>
    d.count > 1 ? `Split into ${d.count} items.` : "Found one item on the page.");
  el("toolSplitSpread").onclick = () => runPageAction("split-spread", "Split spread into two pages.");

  const enterCrop = () => {
    const page = getSelectedPage();
    if (!page) {
      return;
    }
    state.cropDraft = page.edit.crop ? { ...page.edit.crop } : { x: 0.04, y: 0.04, width: 0.92, height: 0.92 };
    state.cropMode = true;
    state.zoom = "fit";
    renderViewer();
  };

  el("toolCropBox").onclick = enterCrop;
  el("barCropBtn").onclick = enterCrop;
  el("cancelCropBtn").onclick = () => {
    state.cropMode = false;
    renderViewer();
  };
  el("applyCropBtn").onclick = async () => {
    state.cropMode = false;
    await updateCurrentPageEdit({ crop: { ...state.cropDraft } });
  };

  // Tone sliders (commit on change)
  const bindSlider = (id, valId, key, fmt) => {
    const input = el(id);
    input.oninput = () => { el(valId).textContent = fmt(input.value); };
    input.onchange = () => updateCurrentPageEdit({ [key]: Number(input.value) });
  };

  bindSlider("deskewSlider", "deskewVal", "deskewDegrees", (v) => `${Number(v).toFixed(2)}°`);
  bindSlider("brightnessSlider", "brightnessVal", "brightness", (v) => String(v));
  bindSlider("contrastSlider", "contrastVal", "contrast", (v) => String(v));
  bindSlider("sharpnessSlider", "sharpnessVal", "sharpness", (v) => String(v));

  // Viewer bar controls
  el("zoomFitBtn").onclick = () => { state.zoom = "fit"; applyZoomStyle(); };
  el("zoomInBtn").onclick = () => { state.zoom = state.zoom === "fit" ? 1.25 : Math.min(3.0, state.zoom + 0.25); applyZoomStyle(); };
  el("zoomOutBtn").onclick = () => { state.zoom = state.zoom === "fit" ? 0.75 : Math.max(0.4, state.zoom - 0.25); applyZoomStyle(); };

  const cmp = el("barCompareBtn");
  cmp.onmousedown = () => { state.comparingRaw = true; renderViewer(); };
  cmp.onmouseup = () => { state.comparingRaw = false; renderViewer(); };
  cmp.onmouseleave = () => { if (state.comparingRaw) { state.comparingRaw = false; renderViewer(); } };

  el("barCopyTextBtn").onclick = () => runPageAction("copy-text", (d) =>
    d.copied ? `Copied ${d.wordCount} words.` : "No readable text found on this page.");
  el("barCopyImgBtn").onclick = () => runPageAction("copy-image", "Copied page image.");
  el("barDeleteBtn").onclick = () => {
    const page = getSelectedPage();
    if (page) {
      deletePage(page.id);
    }
  };

  // Page strip bulk actions
  el("removeBlanksBtn").onclick = async () => {
    const data = await api("/api/pages/remove-blanks", { method: "POST" });
    state.pages = data.pages;
    renderPages();
    showToast(`Removed ${data.removed} blank page${data.removed === 1 ? "" : "s"}.`);
  };

  el("reversePagesBtn").onclick = async () => {
    const data = await api("/api/pages/reverse", { method: "POST" });
    state.pages = data.pages;
    renderPages();
  };

  el("clearPagesBtn").onclick = () => {
    openConfirm(
      "Clear all pages?",
      `Remove all ${state.pages.length} page${state.pages.length === 1 ? "" : "s"} from this document?`,
      "Clear all",
      async () => {
        const data = await api("/api/pages/clear", { method: "POST" });
        state.pages = data.pages;
        renderPages();
      });
  };

  // Settings modal
  const closeSettings = () => el("settingsModal").classList.add("hidden");
  el("settingsBtn").onclick = () => {
    el("scannerHostInput").value = state.settings?.scannerHost || "";
    el("saveFolderInput").value = state.settings?.defaultSaveFolder || "";
    el("filenameTemplateInput").value = state.settings?.filenameTemplate || "{date}_{title}";
    el("settingsModal").classList.remove("hidden");
  };
  el("closeSettingsBtn").onclick = closeSettings;
  el("cancelSettingsBtn").onclick = closeSettings;
  el("settingsModal").onclick = (ev) => { if (ev.target === el("settingsModal")) closeSettings(); };

  el("pickFolderBtn").onclick = async () => {
    const data = await api("/api/os/pick-folder", { method: "POST" });
    if (data.folder) {
      el("saveFolderInput").value = data.folder;
    }
  };

  el("testScannerBtn").onclick = async () => {
    try {
      const data = await api("/api/scanner/test", {
        method: "POST",
        body: { host: el("scannerHostInput").value }
      });
      const probe = data.scanner;
      showToast(probe?.connected
        ? `Connected to ${probe.displayName} at ${probe.host}.`
        : (probe?.errorMessage || "Scanner did not respond."),
        { isError: !probe?.connected });
    } catch (err) {
      showToast(err.message, { isError: true });
    }
  };

  el("saveSettingsBtn").onclick = async () => {
    const data = await api("/api/settings", {
      method: "PUT",
      body: {
        scannerHost: el("scannerHostInput").value,
        defaultSaveFolder: el("saveFolderInput").value,
        filenameTemplate: el("filenameTemplateInput").value
      }
    });
    state.settings = data.settings;
    const today = new Date().toISOString().slice(0, 10);
  el("docTitleInput").placeholder = `${today}_Scan`;
  el("saveFolderSummary").textContent = state.settings.defaultSaveFolder;
    closeSettings();
    refreshScanner(true);
    showToast("Saved settings.");
  };

  // Save Preset modal
  const closePreset = () => el("presetModal").classList.add("hidden");
  el("savePresetBtn").onclick = () => {
    el("presetNameInput").value = "";
    el("presetModal").classList.remove("hidden");
    el("presetNameInput").focus();
  };
  el("closePresetModalBtn").onclick = closePreset;
  el("cancelPresetModalBtn").onclick = closePreset;
  el("presetModal").onclick = (ev) => { if (ev.target === el("presetModal")) closePreset(); };

  el("confirmPresetModalBtn").onclick = async () => {
    const name = el("presetNameInput").value.trim();
    if (!name) {
      return;
    }

    try {
      const data = await api("/api/presets", {
        method: "POST",
        body: {
          name,
          source: state.source,
          dpi: Number(el("dpiSelect").value),
          colourMode: el("colourSelect").value,
          intent: "document",
          paperSize: el("paperSizeSelect").value,
          cleanupMode: el("scanCleanupSelect").value,
          autoCrop: el("autoCropCheck").checked,
          autoDeskew: el("autoDeskewCheck").checked,
          exportFormat: state.exportFormat,
          quality: el("exportQualitySelect").value,
          searchableOcr: el("searchableOcrCheck").checked
        }
      });

      state.presets = data.presets;
      state.activePresetId = data.preset.id;
      renderPresets();
      closePreset();
      showToast(`Saved preset "${name}".`);
    } catch (err) {
      showToast(err.message, { isError: true });
    }
  };

  // Keyboard shortcuts
  window.addEventListener("keydown", (ev) => {
    if (ev.key === "Escape") {
      closeSettings();
      closePreset();
      closeConfirm();
      if (state.cropMode) {
        state.cropMode = false;
        renderViewer();
      }
      return;
    }

    if (isAnyModalOpen()) {
      return;
    }

    if (ev.ctrlKey && ev.key === "Enter") {
      ev.preventDefault();
      triggerScan(false, false);
      return;
    }

    if (ev.ctrlKey && ev.key.toLowerCase() === "s") {
      ev.preventDefault();
      exportDocument(ev.shiftKey);
      return;
    }

    const tag = document.activeElement?.tagName;
    if (tag === "INPUT" || tag === "SELECT" || tag === "TEXTAREA") {
      return;
    }

    if (ev.key.toLowerCase() === "r") {
      rotateBy(90);
    } else if (ev.key.toLowerCase() === "l") {
      rotateBy(-90);
    } else if (ev.key === "Delete" && !ev.repeat) {
      const page = getSelectedPage();
      if (page) {
        deletePage(page.id);
      }
    } else if (ev.key === "ArrowLeft" || ev.key === "ArrowRight") {
      if (state.pages.length < 2) {
        return;
      }
      const idx = state.pages.findIndex((p) => p.id === state.selectedPageId);
      const nextIdx = ev.key === "ArrowLeft"
        ? Math.max(0, idx - 1)
        : Math.min(state.pages.length - 1, idx + 1);
      state.selectedPageId = state.pages[nextIdx].id;
      state.cropMode = false;
      renderPages();
    }
  });

  window.addEventListener("resize", () => {
    if (state.zoom === "fit") {
      applyZoomStyle();
    }
  });
}

async function bootstrapWithToken(token) {
  if (state.bootstrapped) {
    return;
  }

  state.token = token;
  state.bootstrapped = true;

  wireEvents();
  initCropInteractions();

  const data = await api("/api/bootstrap");
  state.settings = data.settings;
  state.presets = data.presets;
  state.pages = data.pages;
  state.scanner = data.scanner;
  state.ocrAvailable = data.ocrAvailable;

  const urlTheme = new URLSearchParams(window.location.search).get("theme");
  applyTheme(urlTheme || state.settings.theme, false);

  const today = new Date().toISOString().slice(0, 10);
  el("docTitleInput").placeholder = `${today}_Scan`;
  el("saveFolderSummary").textContent = state.settings.defaultSaveFolder;
  el("searchableOcrCheck").disabled = !state.ocrAvailable;

  selectPreset(state.settings.activePresetId || state.presets[0]?.id);
  renderScannerStatus();
  renderPages();

  refreshScanner(false);
  setInterval(() => {
    if (!state.isScanning) {
      refreshScanner(false);
    }
  }, 10000);
}

if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener("message", (event) => {
    const msg = event.data;
    if (msg && msg.type === "platen-auth" && typeof msg.token === "string") {
      bootstrapWithToken(msg.token).catch((err) => showToast(err.message, { isError: true }));
    }
  });
}
