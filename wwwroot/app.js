(() => {
  const baseUrl = (window.__AGENT_BASE_URL__ || window.location.origin).replace(/\/$/, "");
  const token = window.__AGENT_TOKEN__ || "";

  let currentState = null;

  async function apiCall(path, options = {}) {
    const headers = {
      "Content-Type": "application/json",
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...(options.headers || {})
    };
    const res = await fetch(`${baseUrl}${path}`, { ...options, headers });
    const json = await res.json().catch(() => ({}));
    if (!res.ok || json.ok === false) {
      throw new Error((json.error && json.error.message) || `HTTP ${res.status}`);
    }
    return json.data;
  }

  // Titlebar native window controls (matches main.hMftk5f lifecycle)
  const titlebar = document.getElementById("titlebar");
  titlebar.addEventListener("mousedown", (e) => {
    if (e.button === 0 && !e.target.closest("button")) {
      apiCall("/agent/app/begin-drag", { method: "POST" }).catch(() => {});
    }
  });

  document.getElementById("btnMinimize").addEventListener("click", () => {
    apiCall("/agent/app/minimize", { method: "POST" }).catch(() => {});
  });
  document.getElementById("btnHideTray").addEventListener("click", () => {
    apiCall("/agent/app/hide", { method: "POST" }).catch(() => {});
  });
  document.getElementById("btnQuit").addEventListener("click", () => {
    apiCall("/agent/app/quit", { method: "POST" }).catch(() => {});
  });

  // Tab navigation
  document.querySelectorAll(".nav-item").forEach((btn) => {
    btn.addEventListener("click", () => {
      document.querySelectorAll(".nav-item").forEach((b) => b.classList.remove("active"));
      document.querySelectorAll(".tab-pane").forEach((p) => p.classList.remove("active"));
      btn.classList.add("active");
      const target = document.getElementById(btn.dataset.tab);
      if (target) target.classList.add("active");
    });
  });

  const FISH_LABELS = {
    Yabbie_Yengeci: "Yabbie Yengeci",
    Altin_Sudak: "Altın Sudak",
    Altin_Ton_Baligi: "Altın Ton Balığı",
    Palamut_Baligi: "Palamut Balığı",
    Kadife_Baligi: "Kadife Balığı",
    Kurbaga_Baligi: "Kurbağa Balığı",
    Zargana: "Zargana",
    Levrek: "Levrek",
    Kral_Yengeci: "Kral Yengeci",
    Deniz_Kizi_Anahtari: "Deniz Kızı Anahtarı",
    Yilan_Basi_Baligi: "Yılan Başı Balığı",
    Dere_Alabaligi: "Dere Alabalığı",
    Sazan: "Sazan",
    Yayin_Baligi: "Yayın Balığı",
    Ot_Sazani: "Ot Sazanı",
    Sudak: "Sudak",
    Ringa: "Ringa Balığı",
    Aynali_Sazan: "Aynalı Sazan",
    Gokkusagi_Alabaligi: "Gökkuşağı Alabalığı",
    Hamsi: "Hamsi",
    Nehir_Alabaligi: "Nehir Alabalığı",
    Som_Baligi: "Som Balığı",
    Tekir_Baligi: "Tekir Balığı",
    Buyuk_Sudak: "Büyük Sudak",
    Sevimli_Balik: "Sevimli Balık",
    Minik_Balik: "Minik Balık",
    Tatli_Su_Karidesi: "Tatlı Su Karidesi",
    Sac_Boyalari: "Saç Boyaları",
    Altin_Yuzuk: "Altın Yüzük",
    Bilge_Kral_ve_Lucy: "Bilge Kral / Lucy",
    Kacagin_Pelerini: "Kaçağın Pelerini",
    Altin_Parcasi: "Altın Parçası",
    Gumus_Anahtar: "Gümüş Anahtar",
    Altin_Anahtar: "Altın Anahtar"
  };

  function renderFishMatrix(state) {
    const container = document.getElementById("fishMatrix");
    container.innerHTML = "";
    const openSet = new Set(state.openFishImages || []);
    const entries = Object.entries(state.fish || {});

    for (const [fishId, checked] of entries) {
      const row = document.createElement("div");
      row.className = "fish-item";

      const label = document.createElement("label");
      const chk = document.createElement("input");
      chk.type = "checkbox";
      chk.checked = !!checked;
      chk.addEventListener("change", () => {
        currentState.fish[fishId] = chk.checked;
        pushStatePatch();
      });

      const span = document.createElement("span");
      span.textContent = FISH_LABELS[fishId] || fishId.replace(/_/g, " ");
      label.appendChild(chk);
      label.appendChild(span);

      const openBtn = document.createElement("button");
      const isOpened = openSet.has(fishId);
      openBtn.className = `open-toggle ${isOpened ? "on" : ""}`;
      openBtn.textContent = isOpened ? "Aç: Aktif" : "Aç: Kapalı";
      openBtn.addEventListener("click", () => {
        const next = new Set(currentState.openFishImages || []);
        if (next.has(fishId)) next.delete(fishId);
        else next.add(fishId);
        currentState.openFishImages = Array.from(next);
        pushStatePatch();
      });

      row.appendChild(label);
      row.appendChild(openBtn);
      container.appendChild(row);
    }
  }

  function renderState(state) {
    if (!state) return;
    currentState = state;

    document.getElementById("appVersion").textContent = `v${state.version || "1.0.0"}`;
    document.getElementById("txtAgentEndpoint").textContent = baseUrl;

    // Bot status
    const dot = document.getElementById("botStatusDot");
    const statusTxt = document.getElementById("botStatusText");
    dot.className = `status-dot ${state.bot.isRunning || state.bot.isPuzzleRunning ? "running" : ""}`;
    statusTxt.textContent = state.bot.message || "Hazır";

    document.getElementById("btnStartBot").disabled = !!state.bot.isRunning;
    document.getElementById("btnStopBot").disabled = !state.bot.isRunning;
    document.getElementById("btnStartPuzzle").disabled = !!state.bot.isPuzzleRunning;
    document.getElementById("btnStopPuzzle").disabled = !state.bot.isPuzzleRunning;

    // Telemetry metrics
    document.getElementById("metricSessionCasts").textContent = state.activity.sessionRodCasts;
    document.getElementById("metricCaughtFish").textContent = state.activity.caughtFishTotal;
    document.getElementById("metricCpm").textContent = Number(state.activity.castsPerMinute || 0).toFixed(1);
    document.getElementById("metricPuzzle").textContent = state.activity.puzzleSolvedTotal;

    // Preferences & Timing
    document.getElementById("selBait").value = state.preferences.bait;
    document.getElementById("selArmor").value = state.preferences.armor;
    document.getElementById("numMaxChannel").value = state.preferences.maxChannel;

    document.getElementById("numBaitDelay").value = state.timeSettings.baitClickDelay;
    document.getElementById("numArmorDelay").value = state.timeSettings.armorClickDelay;
    document.getElementById("numRandomMin").value = state.timeSettings.randomDelayMin;
    document.getElementById("numRandomMax").value = state.timeSettings.randomDelayMax;
    document.getElementById("numPuzzleDelay").value = state.timeSettings.puzzleActionDelay;
    document.getElementById("numMouseSpeed").value = state.timeSettings.mouseSpeed;

    document.getElementById("chkCatchAll").checked = !!state.preferences.catchAllFish;
    document.getElementById("chkOpenCaught").checked = !!state.preferences.openCaughtFish;
    document.getElementById("chkBuyBait").checked = !!state.preferences.buyBaitWhenEmpty;
    document.getElementById("chkChangeChPlayer").checked = !!state.preferences.changeChannelWhenPlayerComes;
    document.getElementById("chkChangeChDeath").checked = !!state.preferences.changeChannelOnDeath;
    document.getElementById("chkCancelAnim").checked = !!state.preferences.cancelAnimation;
    document.getElementById("chkMinimizeStart").checked = !!state.preferences.minimizeOnStart;
    document.getElementById("chkBaitLimit").checked = !!state.preferences.baitSpendLimit;
    document.getElementById("numBaitLimit").value = state.preferences.baitSpendLimitCount || 1000;
    document.getElementById("chkCloseTrade").checked = state.preferences.closeTrade !== false;
    document.getElementById("chkReviveOnDeath").checked = state.preferences.reviveOnDeath !== false;
    document.getElementById("txtTargetFolder").textContent = state.preferences.targetFolder || "Henüz seçilmedi";

    // Proxy
    document.getElementById("txtProxyHost").value = state.proxySettings.host;
    document.getElementById("numProxyPort").value = state.proxySettings.port;
    document.getElementById("txtProxyUser").value = state.proxySettings.username;
    document.getElementById("proxyStatusBadge").textContent = state.proxyStatus.endpoint;

    renderFishMatrix(state);
    renderLogs(state.events || []);
  }

  function renderLogs(events) {
    const logList = document.getElementById("eventLogList");
    logList.innerHTML = "";
    for (const ev of events) {
      const line = document.createElement("div");
      line.className = "log-line";
      const time = document.createElement("span");
      time.className = "log-time";
      time.textContent = `[${ev.at}]`;
      const level = document.createElement("span");
      level.className = `log-level ${ev.level}`;
      level.textContent = `[${ev.level.toUpperCase()}]`;
      const message = document.createElement("span");
      message.textContent = ev.message;
      line.append(time, level, message);
      logList.appendChild(line);
    }
  }

  function collectStateFromInputs() {
    if (!currentState) return {};
    currentState.preferences.bait = document.getElementById("selBait").value;
    currentState.preferences.armor = document.getElementById("selArmor").value;
    currentState.preferences.maxChannel = Number(document.getElementById("numMaxChannel").value) || 6;
    currentState.preferences.catchAllFish = document.getElementById("chkCatchAll").checked;
    currentState.preferences.openCaughtFish = document.getElementById("chkOpenCaught").checked;
    currentState.preferences.buyBaitWhenEmpty = document.getElementById("chkBuyBait").checked;
    currentState.preferences.changeChannelWhenPlayerComes = document.getElementById("chkChangeChPlayer").checked;
    currentState.preferences.changeChannelOnDeath = document.getElementById("chkChangeChDeath").checked;
    currentState.preferences.cancelAnimation = document.getElementById("chkCancelAnim").checked;
    currentState.preferences.minimizeOnStart = document.getElementById("chkMinimizeStart").checked;
    currentState.preferences.baitSpendLimit = document.getElementById("chkBaitLimit").checked;
    currentState.preferences.baitSpendLimitCount = Math.max(1, Number(document.getElementById("numBaitLimit").value) || 1000);
    currentState.preferences.closeTrade = document.getElementById("chkCloseTrade").checked;
    currentState.preferences.reviveOnDeath = document.getElementById("chkReviveOnDeath").checked;

    currentState.timeSettings.baitClickDelay = Number(document.getElementById("numBaitDelay").value) || 250;
    currentState.timeSettings.armorClickDelay = Number(document.getElementById("numArmorDelay").value) || 130;
    currentState.timeSettings.randomDelayMin = Number(document.getElementById("numRandomMin").value) || 25;
    currentState.timeSettings.randomDelayMax = Number(document.getElementById("numRandomMax").value) || 95;
    currentState.timeSettings.puzzleActionDelay = Number(document.getElementById("numPuzzleDelay").value) || 95;
    currentState.timeSettings.mouseSpeed = Number(document.getElementById("numMouseSpeed").value) || 3;

    currentState.proxySettings.host = document.getElementById("txtProxyHost").value.trim() || "127.0.0.1";
    currentState.proxySettings.port = Number(document.getElementById("numProxyPort").value) || 1080;
    currentState.proxySettings.username = document.getElementById("txtProxyUser").value.trim();
    currentState.proxySettings.password = document.getElementById("txtProxyPass").value;

    return {
      fish: currentState.fish,
      openFishImages: currentState.openFishImages,
      preferences: currentState.preferences,
      timeSettings: currentState.timeSettings,
      shortcuts: currentState.shortcuts,
      proxySettings: currentState.proxySettings
    };
  }

  async function pushStatePatch() {
    const payload = collectStateFromInputs();
    const updated = await apiCall("/agent/state", {
      method: "PATCH",
      body: JSON.stringify(payload)
    });
    renderState(updated);
  }

  // Wire buttons
  document.getElementById("btnSaveQuickConfig").addEventListener("click", pushStatePatch);

  // Tüm form alanları değiştiğinde otomatik kaydet (debounce).
  // Önceden yalnızca "Kaydet" düğmesi yazıyordu: kullanıcı "Tümünü Tut"ü
  // işaretleyip F5'e basınca bot diskteki eski değerle başlıyor, ardından gelen
  // state yayını tiki geri kapatıyordu.
  let saveTimer = null;
  function scheduleAutoSave() {
    if (saveTimer) clearTimeout(saveTimer);
    saveTimer = setTimeout(() => {
      saveTimer = null;
      pushStatePatch().catch((err) => console.error("Otomatik kaydetme hatası:", err));
    }, 400);
  }

  const autoSaveIds = [
    "selBait", "selArmor", "numMaxChannel",
    "numBaitDelay", "numArmorDelay", "numRandomMin", "numRandomMax",
    "numPuzzleDelay", "numMouseSpeed",
    "chkCatchAll", "chkOpenCaught", "chkBuyBait",
    "chkChangeChPlayer", "chkChangeChDeath", "chkCancelAnim", "chkMinimizeStart",
    "chkBaitLimit", "numBaitLimit", "chkCloseTrade", "chkReviveOnDeath",
    "txtProxyHost", "numProxyPort", "txtProxyUser", "txtProxyPass"
  ];

  for (const id of autoSaveIds) {
    const el = document.getElementById(id);
    if (!el) continue;
    if (el.type === "checkbox") {
      // Onay kutuları anında kaydedilir: bot başlatmadan hemen önce
      // işaretlenmiş olabilir, 400 ms beklemek yarış koşulu yaratıyordu.
      el.addEventListener("change", () => {
        pushStatePatch().catch((err) => console.error("Kaydetme hatası:", err));
      });
      continue;
    }
    el.addEventListener("change", scheduleAutoSave);
    if (el.type === "number" || el.type === "text") {
      el.addEventListener("input", scheduleAutoSave);
    }
  }

  // Ekran teşhisi: hangi şablon nerede eşleşiyor? Sonuç loga yazılır,
  // böylece port/script uğraşmadan doğrudan arayüzden görülür.
  const btnScan = document.getElementById("btnScanScreen");
  if (btnScan) {
    btnScan.addEventListener("click", async () => {
      btnScan.disabled = true;
      const prev = btnScan.textContent;
      btnScan.textContent = "Taranıyor...";
      try {
        await apiCall("/agent/debug/scan-log", { method: "POST" });
      } catch (err) {
        alert("Tarama başarısız: " + err.message);
      } finally {
        btnScan.disabled = false;
        btnScan.textContent = prev;
      }
    });
  }
  document.getElementById("btnSaveTiming").addEventListener("click", pushStatePatch);

  document.getElementById("btnSelectAllFish").addEventListener("click", () => {
    if (!currentState) return;
    Object.keys(currentState.fish).forEach((k) => (currentState.fish[k] = true));
    pushStatePatch();
  });
  document.getElementById("btnClearAllFish").addEventListener("click", () => {
    if (!currentState) return;
    Object.keys(currentState.fish).forEach((k) => (currentState.fish[k] = false));
    pushStatePatch();
  });

  document.getElementById("btnStartBot").addEventListener("click", () =>
    apiCall("/agent/bot/start", { method: "POST" }).then(renderState).catch(alert)
  );
  document.getElementById("btnStopBot").addEventListener("click", () =>
    apiCall("/agent/bot/stop", { method: "POST" }).then(renderState).catch(alert)
  );
  document.getElementById("btnGrillFish").addEventListener("click", () =>
    apiCall("/agent/bot/grill-fish", { method: "POST" }).then(renderState)
  );
  document.getElementById("btnBuyBait").addEventListener("click", () =>
    apiCall("/agent/bot/buy-bait", { method: "POST" }).then(renderState)
  );
  const btnSim = document.getElementById("btnOpenSimulator");
  if (btnSim) {
    btnSim.addEventListener("click", () =>
      apiCall("/agent/app/open-simulator", { method: "POST" })
    );
  }
  document.getElementById("btnResetMetrics").addEventListener("click", () =>
    apiCall("/agent/activity/reset", { method: "POST" }).then(renderState)
  );

  // Puzzle & Proxy
  document.getElementById("btnScanPuzzle").addEventListener("click", () =>
    apiCall("/agent/bot/puzzle/scan", { method: "POST" }).then(renderState)
  );
  document.getElementById("btnStartPuzzle").addEventListener("click", () =>
    apiCall("/agent/bot/puzzle/start", { method: "POST" }).then(renderState).catch(alert)
  );
  document.getElementById("btnStopPuzzle").addEventListener("click", () =>
    apiCall("/agent/bot/puzzle/stop", { method: "POST" }).then(renderState)
  );

  document.getElementById("btnVerifyProxy").addEventListener("click", async () => {
    await pushStatePatch();
    apiCall("/agent/proxy/verify", { method: "POST" }).then(renderState);
  });
  document.getElementById("btnStartProxy").addEventListener("click", async () => {
    await pushStatePatch();
    apiCall("/agent/proxy/start", { method: "POST" }).then(renderState);
  });
  document.getElementById("btnStopProxy").addEventListener("click", () =>
    apiCall("/agent/proxy/stop", { method: "POST" }).then(renderState)
  );

  // Folder picker & JSON export
  document.getElementById("btnSelectFolder").addEventListener("click", () =>
    apiCall("/agent/system/select-metin2-folder", { method: "POST" }).then(renderState)
  );
  document.getElementById("btnExportJson").addEventListener("click", () => {
    if (!currentState) return;
    const blob = new Blob([JSON.stringify(currentState, null, 2)], { type: "application/json" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = `enerji-balik-ayarlar-${new Date().toISOString().slice(0, 10)}.json`;
    a.click();
  });

  // Connect WebSocket (/ws) + Initial State Fetch
  function connectWebSocket() {
    const wsUrl = baseUrl.replace(/^http/, "ws") + "/ws";
    const wsBadge = document.getElementById("wsBadge");
    const ws = new WebSocket(wsUrl, token);

    ws.onopen = () => {
      wsBadge.textContent = "WS: Bağlı (Canlı)";
    };
    ws.onmessage = (ev) => {
      try {
        const msg = JSON.parse(ev.data);
        if (msg.type === "state_snapshot" && msg.data) {
          renderState(msg.data);
        }
      } catch {}
    };
    ws.onclose = () => {
      wsBadge.textContent = "WS: Yeniden Bağlanıyor...";
      setTimeout(connectWebSocket, 2000);
    };
  }

  apiCall("/agent/state").then(renderState).catch(console.error);
  connectWebSocket();
})();
