/**
 * Dojin-Kuroko Web Runtime (v0.1)
 * Zero-dependency HTML5 / itch.io player for Game IR v1 JSON.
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
    projectTitle: document.getElementById("project-title"),
    dialogueBox: document.getElementById("dialogue-box"),
    speakerName: document.getElementById("speaker-name"),
    dialogueText: document.getElementById("dialogue-text"),
    choiceLayer: document.getElementById("choice-layer"),
    choiceList: document.getElementById("choice-list"),
    backlogLayer: document.getElementById("backlog-layer"),
    backlogItems: document.getElementById("backlog-items"),
    toast: document.getElementById("toast"),
    btnBacklog: document.getElementById("btn-backlog"),
    btnCloseBacklog: document.getElementById("btn-close-backlog"),
    btnSave: document.getElementById("btn-save"),
    btnLoad: document.getElementById("btn-load"),
    btnMute: document.getElementById("btn-mute"),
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
  let muted = false;
  let bgmAudio = new Audio();
  let voiceAudio = new Audio();
  let seAudio = new Audio();
  bgmAudio.loop = true;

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

  function evalCondition(expr) {
    if (!expr) return true;
    const m = expr.trim().match(/^([a-zA-Z0-9_.-]+)\s*(==|!=|>=|<=|>|<)\s*(.+)$/);
    if (!m) {
      return Boolean(state.flags[expr.trim()]);
    }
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
  }

  function renderSprites() {
    for (const slotKey of ["left", "center", "right"]) {
      const container = el.slots[slotKey];
      container.innerHTML = "";
      const info = state.sprites[slotKey];
      if (!info) continue;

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
          <div class="char-badge" style="color:${nameColor}">${charDef?.display_name || info.characterId}</div>
          <div class="expr-badge">${info.expression}</div>
        `;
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
    bgmAudio.muted = muted;
    bgmAudio.play().catch(() => {});
  }

  function playVoice(path) {
    voiceAudio.pause();
    const url = resolvePath(path);
    if (!url || muted) return;
    voiceAudio.src = url;
    voiceAudio.play().catch(() => {});
  }

  function playSe(assetId) {
    const asset = ir.assets?.se?.[assetId];
    const url = resolvePath(asset?.path);
    if (!url || muted) return;
    seAudio.src = url;
    seAudio.play().catch(() => {});
  }

  function step() {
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
      el.dialogueText.textContent = "— End of Scenario — (Click to restart)";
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
        el.dialogueText.textContent = node.text;
        el.dialogueBox.classList.remove("hidden");

        state.backlog.push({ speaker: speaker || "Narration", text: node.text });
        if (state.backlog.length > 100) state.backlog.shift();

        if (node.voice?.enabled !== false && node.voice?.path) {
          playVoice(node.voice.path);
        }
        waitingForClick = true;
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

  function startFromBeginning() {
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
    if (waitingForClick && snapshot.nodeIndex > 0) {
      snapshot.nodeIndex -= 1;
    }
    localStorage.setItem(saveKey(), JSON.stringify(snapshot));
    showToast("Quick Saved");
  }

  function loadGame() {
    const raw = localStorage.getItem(saveKey());
    if (!raw) {
      showToast("No Save Data");
      return;
    }
    state = JSON.parse(raw);
    step._finished = false;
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

  el.stage.addEventListener("click", () => {
    if (waitingForChoice || !el.backlogLayer.classList.contains("hidden")) return;
    if (step._finished) {
      startFromBeginning();
      return;
    }
    if (waitingForClick) {
      waitingForClick = false;
      step();
    }
  });

  document.addEventListener("keydown", (e) => {
    if (e.code === "Space" || e.code === "Enter") {
      e.preventDefault();
      el.stage.click();
    }
  });

  el.btnBacklog.addEventListener("click", (e) => { e.stopPropagation(); openBacklog(); });
  el.btnCloseBacklog.addEventListener("click", (e) => { e.stopPropagation(); el.backlogLayer.classList.add("hidden"); });
  el.btnSave.addEventListener("click", (e) => { e.stopPropagation(); saveGame(); });
  el.btnLoad.addEventListener("click", (e) => { e.stopPropagation(); loadGame(); });
  el.btnMute.addEventListener("click", (e) => {
    e.stopPropagation();
    muted = !muted;
    bgmAudio.muted = muted;
    voiceAudio.muted = muted;
    seAudio.muted = muted;
    el.btnMute.textContent = muted ? "Audio: OFF" : "Audio: ON";
  });

  fetch(irUrl)
    .then((res) => {
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      return res.json();
    })
    .then((data) => {
      ir = data;
      document.title = ir.project.title;
      el.projectTitle.textContent = ir.project.title;
      startFromBeginning();
    })
    .catch((err) => {
      el.dialogueBox.classList.remove("hidden");
      el.speakerName.textContent = "Load Error";
      el.dialogueText.textContent = `Could not load ${irUrl}: ${err.message}\n(Hint: serve the repository with a local HTTP server, e.g. 'npx serve .' or 'python -m http.server')`;
    });
})();
