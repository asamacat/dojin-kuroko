/**
 * Dojin-Kuroko Web Runtime (v0.2)
 * Zero-dependency HTML5 / itch.io player for Game IR v1 JSON.
 * Features: Title screen, typewriter text, speaker highlight, audio sliders,
 * Auto-play, SLG status HUD chips, quick save/load, backlog.
 */
(function () {
  "use strict";

  const params = new URLSearchParams(window.location.search);
  const irUrl = params.get("ir") || "./game.ir.json";
  const baseDir = irUrl.substring(0, irUrl.lastIndexOf("/") + 1);

  const el = {
    stage: document.getElementById("stage"),
    bgLayer: document.getElementById("bg-layer"),
    cgLayer: document.getElementById("cg-layer"),
    slots: {
      left: document.getElementById("slot-left"),
      center: document.getElementById("slot-center"),
      right: document.getElementById("slot-right"),
    },
    titleScreen: document.getElementById("title-screen"),
    titleHeading: document.getElementById("title-heading"),
    btnStartNew: document.getElementById("btn-start-new"),
    btnStartContinue: document.getElementById("btn-start-continue"),
    hud: document.getElementById("hud"),
    projectTitle: document.getElementById("project-title"),
    statsBar: document.getElementById("stats-bar"),
    dialogueBox: document.getElementById("dialogue-box"),
    speakerName: document.getElementById("speaker-name"),
    dialogueText: document.getElementById("dialogue-text"),
    nextIndicator: document.getElementById("next-indicator"),
    choiceLayer: document.getElementById("choice-layer"),
    choiceList: document.getElementById("choice-list"),
    backlogLayer: document.getElementById("backlog-layer"),
    backlogItems: document.getElementById("backlog-items"),
    settingsLayer: document.getElementById("settings-layer"),
    toast: document.getElementById("toast"),
    btnAuto: document.getElementById("btn-auto"),
    btnBacklog: document.getElementById("btn-backlog"),
    btnCloseBacklog: document.getElementById("btn-close-backlog"),
    btnSave: document.getElementById("btn-save"),
    btnLoad: document.getElementById("btn-load"),
    btnSettings: document.getElementById("btn-settings"),
    btnCloseSettings: document.getElementById("btn-close-settings"),
    volBgm: document.getElementById("vol-bgm"),
    volVoice: document.getElementById("vol-voice"),
    volSe: document.getElementById("vol-se"),
    textSpeed: document.getElementById("text-speed"),
  };

  let ir = null;
  let state = {
    sceneId: null,
    nodeIndex: 0,
    flags: {},
    sprites: { left: null, center: null, right: null },
    bg: null,
    cg: null,
    bgm: null,
    backlog: [],
  };

  let waitingForClick = false;
  let waitingForChoice = false;
  let autoPlay = false;
  let autoTimer = null;

  // Typewriter state
  let typingTimer = null;
  let fullDialogueText = "";
  let isTyping = false;

  // Audio elements
  const bgmAudio = new Audio();
  const voiceAudio = new Audio();
  const seAudio = new Audio();
  bgmAudio.loop = true;
  bgmAudio.volume = parseFloat(el.volBgm.value);
  voiceAudio.volume = parseFloat(el.volVoice.value);
  seAudio.volume = parseFloat(el.volSe.value);

  function resolvePath(assetPath) {
    if (!assetPath) return null;
    if (/^(https?:)?\/\//.test(assetPath) || assetPath.startsWith("data:")) {
      return assetPath;
    }
    return baseDir + assetPath.replace(/^\.\//, "");
  }

  function showToast(message) {
    el.toast.textContent = message;
    el.toast.classList.remove("hidden");
    clearTimeout(showToast._timer);
    showToast._timer = setTimeout(() => el.toast.classList.add("hidden"), 1800);
  }

  function renderStatsBar() {
    el.statsBar.innerHTML = "";
    for (const [k, v] of Object.entries(state.flags || {})) {
      if (typeof v === "number") {
        const chip = document.createElement("span");
        chip.className = "stat-chip";
        chip.textContent = `${k}: ${v}`;
        el.statsBar.appendChild(chip);
      }
    }
  }

  function evalCondition(expr) {
    if (!expr) return true;
    const m = expr.trim().match(/^([a-zA-Z0-9_.-]+)\s*(==|!=|>=|<=|>|<)\s*(.+)$/);
    if (!m) return Boolean(state.flags[expr.trim()]);

    const [, key, op, rawVal] = m;
    const left = state.flags[key];
    let right = rawVal.trim();
    if (right === "true") right = true;
    else if (right === "false") right = false;
    else if (!Number.isNaN(Number(right))) right = Number(right);
    else right = right.replace(/^["']|["']$/g, "");

    switch (op) {
      case "==": return left === right;
      case "!=": return left !== right;
      case ">=": return Number(left) >= Number(right);
      case "<=": return Number(left) <= Number(right);
      case ">": return Number(left) > Number(right);
      case "<": return Number(left) < Number(right);
      default: return false;
    }
  }

  function renderBackground(assetId) {
    state.bg = assetId;
    el.bgLayer.classList.add("fading");
    setTimeout(() => {
      el.bgLayer.innerHTML = "";
      const asset = ir.assets?.backgrounds?.[assetId];
      const url = resolvePath(asset?.path);
      if (url) {
        el.bgLayer.style.backgroundImage = `url("${url}")`;
      } else {
        el.bgLayer.style.backgroundImage = "none";
        const ph = document.createElement("div");
        ph.className = "bg-placeholder";
        ph.textContent = `[BG Placeholder: ${assetId}${asset?.prompt ? " — " + asset.prompt : ""}]`;
        el.bgLayer.appendChild(ph);
      }
      el.bgLayer.classList.remove("fading");
    }, 120);
  }

  function renderSprites(activeSpeakerId = null) {
    for (const slotKey of ["left", "center", "right"]) {
      const container = el.slots[slotKey];
      container.innerHTML = "";
      container.classList.remove("dimmed", "speaking");

      const info = state.sprites[slotKey];
      if (!info) continue;

      if (activeSpeakerId) {
        if (info.characterId === activeSpeakerId) container.classList.add("speaking");
        else container.classList.add("dimmed");
      }

      const charDef = ir.characters?.[info.characterId];
      const exprDef = charDef?.image_profile?.expressions?.[info.expression];
      const url = resolvePath(exprDef?.path);

      if (url) {
        const img = document.createElement("img");
        img.src = url;
        img.alt = `${charDef?.display_name || info.characterId} (${info.expression})`;
        container.appendChild(img);
      } else {
        const ph = document.createElement("div");
        ph.className = "sprite-placeholder";
        const nameColor = charDef?.name_color || "#7c9cff";
        ph.style.borderColor = nameColor;
        ph.innerHTML = `
          <div class="char-badge" style="color:${nameColor}"></div>
          <div class="expr-badge"></div>
        `;
        ph.querySelector(".char-badge").textContent = charDef?.display_name || info.characterId;
        ph.querySelector(".expr-badge").textContent = info.expression;
        container.appendChild(ph);
      }
    }
  }

  function renderCg(assetId, visible) {
    if (!visible || !assetId) {
      state.cg = null;
      el.cgLayer.classList.add("hidden");
      el.cgLayer.innerHTML = "";
      return;
    }
    state.cg = assetId;
    const asset = ir.assets?.cgs?.[assetId];
    const url = resolvePath(asset?.path);
    el.cgLayer.innerHTML = "";
    if (url) {
      const img = document.createElement("img");
      img.src = url;
      img.alt = assetId;
      el.cgLayer.appendChild(img);
    } else {
      const ph = document.createElement("div");
      ph.className = "bg-placeholder";
      ph.textContent = `[CG Placeholder: ${assetId}${asset?.prompt ? " — " + asset.prompt : ""}]`;
      el.cgLayer.appendChild(ph);
    }
    el.cgLayer.classList.remove("hidden");
  }

  function playBgm(assetId, action) {
    if (action === "stop" || !assetId) {
      state.bgm = null;
      bgmAudio.pause();
      bgmAudio.currentTime = 0;
      return;
    }
    state.bgm = assetId;
    const asset = ir.assets?.bgm?.[assetId];
    const url = resolvePath(asset?.path);
    if (!url) return;
    bgmAudio.src = url;
    bgmAudio.loop = asset?.loop !== false;
    bgmAudio.play().catch(() => {});
  }

  function playVoice(path) {
    voiceAudio.pause();
    const url = resolvePath(path);
    if (!url) return;
    voiceAudio.src = url;
    voiceAudio.play().catch(() => {});
  }

  function playSe(assetId) {
    const asset = ir.assets?.se?.[assetId];
    const url = resolvePath(asset?.path);
    if (!url) return;
    seAudio.src = url;
    seAudio.play().catch(() => {});
  }

  function scheduleAutoAdvance() {
    clearTimeout(autoTimer);
    if (!autoPlay || !waitingForClick || waitingForChoice) return;
    autoTimer = setTimeout(() => {
      if (autoPlay && waitingForClick && !isTyping) {
        waitingForClick = false;
        step();
      }
    }, 1700);
  }

  function startTypewriter(text) {
    clearInterval(typingTimer);
    clearTimeout(autoTimer);
    fullDialogueText = text;
    const speed = parseInt(el.textSpeed.value, 10);

    if (speed <= 0) {
      el.dialogueText.textContent = text;
      isTyping = false;
      el.nextIndicator.classList.remove("hidden");
      scheduleAutoAdvance();
      return;
    }

    el.dialogueText.textContent = "";
    el.nextIndicator.classList.add("hidden");
    isTyping = true;
    let idx = 0;
    const chars = Array.from(text);

    typingTimer = setInterval(() => {
      idx += 1;
      el.dialogueText.textContent = chars.slice(0, idx).join("");
      if (idx >= chars.length) {
        finishTypewriter();
      }
    }, speed);
  }

  function finishTypewriter() {
    clearInterval(typingTimer);
    el.dialogueText.textContent = fullDialogueText;
    isTyping = false;
    el.nextIndicator.classList.remove("hidden");
    scheduleAutoAdvance();
  }

  function step() {
    clearTimeout(autoTimer);
    const scene = ir.scenes?.[state.sceneId];
    if (!scene) {
      el.dialogueBox.classList.remove("hidden");
      el.speakerName.textContent = "System";
      el.dialogueText.textContent = `Scene "${state.sceneId}" not found.`;
      return;
    }

    if (state.nodeIndex >= scene.nodes.length) {
      el.dialogueBox.classList.remove("hidden");
      el.speakerName.textContent = "FIN";
      el.speakerName.style.color = "#7c9cff";
      startTypewriter("— End of Scenario — (Click to return to Title)");
      waitingForClick = true;
      step._finished = true;
      return;
    }

    const node = scene.nodes[state.nodeIndex];
    state.nodeIndex += 1;

    switch (node.type) {
      case "bg":
        renderBackground(node.asset_id);
        step();
        break;

      case "sprite": {
        const slot = node.slot || "center";
        if (node.visible === false) {
          state.sprites[slot] = null;
        } else {
          state.sprites[slot] = {
            characterId: node.character_id,
            expression: node.expression || "neutral",
          };
        }
        renderSprites();
        step();
        break;
      }

      case "cg":
        renderCg(node.asset_id, node.visible !== false);
        step();
        break;

      case "bgm":
        playBgm(node.asset_id, node.action || "play");
        step();
        break;

      case "se":
        playSe(node.asset_id);
        step();
        break;

      case "set_flag": {
        const op = node.op || "set";
        const cur = state.flags[node.key];
        if (op === "add") state.flags[node.key] = Number(cur || 0) + Number(node.value);
        else if (op === "sub") state.flags[node.key] = Number(cur || 0) - Number(node.value);
        else state.flags[node.key] = node.value;
        renderStatsBar();
        step();
        break;
      }

      case "jump":
        if (evalCondition(node.condition)) {
          state.sceneId = node.scene_id;
          state.nodeIndex = 0;
        }
        step();
        break;

      case "wait":
        setTimeout(() => step(), Math.round((node.seconds || 0.5) * 1000));
        break;

      case "say": {
        const charDef = node.character_id ? ir.characters?.[node.character_id] : null;
        const speaker = charDef?.display_name || "";
        el.speakerName.textContent = speaker;
        el.speakerName.style.color = charDef?.name_color || "#7c9cff";
        el.dialogueBox.classList.remove("hidden");

        renderSprites(node.character_id || null);

        state.backlog.push({ speaker: speaker || "Narration", text: node.text });
        if (state.backlog.length > 100) state.backlog.shift();

        if (node.voice?.enabled !== false && node.voice?.path) {
          playVoice(node.voice.path);
        }

        waitingForClick = true;
        startTypewriter(node.text);
        break;
      }

      case "choice": {
        const available = (node.options || []).filter((opt) => evalCondition(opt.condition));
        el.choiceList.innerHTML = "";
        for (const opt of available) {
          const btn = document.createElement("button");
          btn.type = "button";
          btn.className = "choice-btn";
          btn.textContent = opt.label;
          btn.addEventListener("click", (e) => {
            e.stopPropagation();
            el.choiceLayer.classList.add("hidden");
            waitingForChoice = false;
            state.sceneId = opt.jump_scene;
            state.nodeIndex = 0;
            step();
          });
          el.choiceList.appendChild(btn);
        }
        el.choiceLayer.classList.remove("hidden");
        waitingForChoice = true;
        break;
      }

      default:
        step();
    }
  }

  function showTitleScreen() {
    step._finished = false;
    playBgm(null, "stop");
    voiceAudio.pause();
    el.hud.classList.add("hidden");
    el.dialogueBox.classList.add("hidden");
    el.titleScreen.classList.remove("hidden");

    if (localStorage.getItem(saveKey())) {
      el.btnStartContinue.classList.remove("hidden");
    } else {
      el.btnStartContinue.classList.add("hidden");
    }
  }

  function startFromBeginning() {
    el.titleScreen.classList.add("hidden");
    el.hud.classList.remove("hidden");
    step._finished = false;
    state = {
      sceneId: ir.project.entry_scene,
      nodeIndex: 0,
      flags: structuredClone(ir.project.flags || {}),
      sprites: { left: null, center: null, right: null },
      bg: null,
      cg: null,
      bgm: null,
      backlog: [],
    };
    el.bgLayer.innerHTML = "";
    el.bgLayer.style.backgroundImage = "none";
    renderStatsBar();
    renderSprites();
    renderCg(null, false);
    playBgm(null, "stop");
    step();
  }

  function saveKey() {
    return `dojin-kuroko:save:${ir?.project?.id || "default"}`;
  }

  function saveGame() {
    const snapshot = structuredClone(state);
    if (waitingForClick && snapshot.nodeIndex > 0) snapshot.nodeIndex -= 1;
    localStorage.setItem(saveKey(), JSON.stringify(snapshot));
    showToast("Quick Saved");
  }

  function loadGame() {
    const raw = localStorage.getItem(saveKey());
    if (!raw) {
      showToast("No Save Data");
      return;
    }
    el.titleScreen.classList.add("hidden");
    el.hud.classList.remove("hidden");
    state = JSON.parse(raw);
    step._finished = false;
    renderStatsBar();
    if (state.bg) renderBackground(state.bg);
    renderSprites();
    renderCg(state.cg, Boolean(state.cg));
    if (state.bgm) playBgm(state.bgm, "play");
    el.choiceLayer.classList.add("hidden");
    waitingForChoice = false;
    waitingForClick = false;
    showToast("Quick Loaded");
    step();
  }

  function openBacklog() {
    el.backlogItems.innerHTML = "";
    for (const item of state.backlog) {
      const div = document.createElement("div");
      div.className = "backlog-entry";
      div.innerHTML = `<div class="speaker"></div><div class="text"></div>`;
      div.querySelector(".speaker").textContent = item.speaker;
      div.querySelector(".text").textContent = item.text;
      el.backlogItems.appendChild(div);
    }
    el.backlogLayer.classList.remove("hidden");
    el.backlogItems.scrollTop = el.backlogItems.scrollHeight;
  }

  function hasOpenModal() {
    return !el.titleScreen.classList.contains("hidden") ||
      !el.backlogLayer.classList.contains("hidden") ||
      !el.settingsLayer.classList.contains("hidden");
  }

  el.stage.addEventListener("click", () => {
    if (waitingForChoice || hasOpenModal()) return;
    if (isTyping) {
      finishTypewriter();
      return;
    }
    if (step._finished) {
      showTitleScreen();
      return;
    }
    if (waitingForClick) {
      waitingForClick = false;
      step();
    }
  });

  document.addEventListener("keydown", (e) => {
    if (e.code === "Space" || e.code === "Enter") {
      if (hasOpenModal()) return;
      e.preventDefault();
      el.stage.click();
    }
  });

  el.btnStartNew.addEventListener("click", (e) => { e.stopPropagation(); startFromBeginning(); });
  el.btnStartContinue.addEventListener("click", (e) => { e.stopPropagation(); loadGame(); });
  el.btnAuto.addEventListener("click", (e) => {
    e.stopPropagation();
    autoPlay = !autoPlay;
    el.btnAuto.textContent = autoPlay ? "Auto: ON" : "Auto: OFF";
    el.btnAuto.classList.toggle("active", autoPlay);
    if (autoPlay && !isTyping) scheduleAutoAdvance();
    else clearTimeout(autoTimer);
  });
  el.btnBacklog.addEventListener("click", (e) => { e.stopPropagation(); openBacklog(); });
  el.btnCloseBacklog.addEventListener("click", (e) => { e.stopPropagation(); el.backlogLayer.classList.add("hidden"); });
  el.btnSave.addEventListener("click", (e) => { e.stopPropagation(); saveGame(); });
  el.btnLoad.addEventListener("click", (e) => { e.stopPropagation(); loadGame(); });
  el.btnSettings.addEventListener("click", (e) => { e.stopPropagation(); el.settingsLayer.classList.remove("hidden"); });
  el.btnCloseSettings.addEventListener("click", (e) => { e.stopPropagation(); el.settingsLayer.classList.add("hidden"); });

  el.volBgm.addEventListener("input", () => { bgmAudio.volume = parseFloat(el.volBgm.value); });
  el.volVoice.addEventListener("input", () => { voiceAudio.volume = parseFloat(el.volVoice.value); });
  el.volSe.addEventListener("input", () => { seAudio.volume = parseFloat(el.volSe.value); });

  fetch(irUrl)
    .then((res) => {
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      return res.json();
    })
    .then((data) => {
      ir = data;
      document.title = ir.project.title;
      el.projectTitle.textContent = ir.project.title;
      el.titleHeading.textContent = ir.project.title;
      showTitleScreen();
    })
    .catch((err) => {
      el.titleScreen.classList.add("hidden");
      el.dialogueBox.classList.remove("hidden");
      el.speakerName.textContent = "Load Error";
      el.dialogueText.textContent = `Could not load ${irUrl}: ${err.message}\n(Hint: serve with 'npx serve .' or 'python -m http.server')`;
    });
})();
