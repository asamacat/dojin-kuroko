/**
 * Dojin-Kuroko Multi-Genre Runtime: Card Battler (v0.1)
 * Zero-dependency HTML5 deckbuilder powered by declarative card.ir.json + Web Audio SFX.
 */
(function () {
  "use strict";

  const params = new URLSearchParams(window.location.search);
  const irUrl = params.get("ir") || "./card.ir.json";

  const el = {
    title: document.getElementById("game-title"),
    playerPanel: document.getElementById("player-panel"),
    enemyPanel: document.getElementById("enemy-panel"),
    playerName: document.getElementById("player-name"),
    enemyName: document.getElementById("enemy-name"),
    playerHpBar: document.getElementById("player-hp-bar"),
    playerHpText: document.getElementById("player-hp-text"),
    playerBlock: document.getElementById("player-block"),
    playerEnergy: document.getElementById("player-energy"),
    enemyHpBar: document.getElementById("enemy-hp-bar"),
    enemyHpText: document.getElementById("enemy-hp-text"),
    enemyBlock: document.getElementById("enemy-block"),
    enemyIntent: document.getElementById("enemy-intent"),
    turnBadge: document.getElementById("turn-badge"),
    voiceBubble: document.getElementById("voice-bubble"),
    drawCount: document.getElementById("draw-count"),
    discardCount: document.getElementById("discard-count"),
    handCards: document.getElementById("hand-cards"),
    btnEndTurn: document.getElementById("btn-end-turn"),
    btnReset: document.getElementById("btn-reset"),
    resultOverlay: document.getElementById("result-overlay"),
    resultTitle: document.getElementById("result-title"),
    resultDesc: document.getElementById("result-desc"),
    btnPlayAgain: document.getElementById("btn-play-again"),
  };

  let ir = null;
  let audioCtx = null;
  let g = null;

  function playTone(freq, dur = 0.14, type = "triangle", gainVal = 0.15) {
    try {
      audioCtx = audioCtx || new (window.AudioContext || window.webkitAudioContext)();
      const osc = audioCtx.createOscillator();
      const gain = audioCtx.createGain();
      osc.type = type;
      osc.frequency.setValueAtTime(freq, audioCtx.currentTime);
      gain.gain.setValueAtTime(gainVal, audioCtx.currentTime);
      gain.gain.exponentialRampToValueAtTime(0.001, audioCtx.currentTime + dur);
      osc.connect(gain);
      gain.connect(audioCtx.destination);
      osc.start();
      osc.stop(audioCtx.currentTime + dur);
    } catch {
      // Audio unavailable
    }
  }

  function shuffle(arr) {
    const a = [...arr];
    for (let i = a.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [a[i], a[j]] = [a[j], a[i]];
    }
    return a;
  }

  function shake(node) {
    node.classList.remove("shake");
    void node.offsetWidth;
    node.classList.add("shake");
  }

  function drawCards(count) {
    for (let i = 0; i < count; i++) {
      if (g.drawPile.length === 0) {
        if (g.discardPile.length === 0) break;
        g.drawPile = shuffle(g.discardPile);
        g.discardPile = [];
      }
      g.hand.push(g.drawPile.pop());
    }
  }

  function startBattle() {
    el.resultOverlay.classList.add("hidden");
    g = {
      turn: 1,
      playerHp: ir.player.max_hp,
      playerMaxHp: ir.player.max_hp,
      playerBlock: 0,
      energy: ir.player.max_energy,
      maxEnergy: ir.player.max_energy,
      enemyHp: ir.enemy.max_hp,
      enemyMaxHp: ir.enemy.max_hp,
      enemyBlock: 0,
      patternIdx: 0,
      drawPile: shuffle(ir.player.starting_deck),
      hand: [],
      discardPile: [],
      finished: false,
    };

    drawCards(ir.player.draw_per_turn);
    el.voiceBubble.textContent = `「${ir.enemy.name}」が現れた！カードを使って勝利しよう！`;
    render();
  }

  function playCard(handIndex) {
    if (g.finished) return;
    const cardId = g.hand[handIndex];
    const card = ir.cards[cardId];
    if (!card || card.cost > g.energy) return;

    g.energy -= card.cost;
    g.hand.splice(handIndex, 1);
    g.discardPile.push(cardId);

    const logs = [];
    if (card.damage) {
      let dmg = card.damage;
      const blocked = Math.min(g.enemyBlock, dmg);
      g.enemyBlock -= blocked;
      dmg -= blocked;
      g.enemyHp = Math.max(0, g.enemyHp - dmg);
      shake(el.enemyPanel);
      playTone(220, 0.16, "sawtooth", 0.12);
      logs.push(`${dmg} ダメージ！`);
    }
    if (card.block) {
      g.playerBlock += card.block;
      playTone(440, 0.14, "sine", 0.12);
      logs.push(`ブロック +${card.block}`);
    }
    if (card.heal) {
      const before = g.playerHp;
      g.playerHp = Math.min(g.playerMaxHp, g.playerHp + card.heal);
      playTone(660, 0.2, "triangle", 0.12);
      logs.push(`HP +${g.playerHp - before}`);
    }
    if (card.draw) {
      drawCards(card.draw);
      logs.push(`${card.draw}枚ドロー`);
    }

    el.voiceBubble.textContent = `${ir.player.name}「${card.voice_text || card.name}」 (${logs.join(" / ")})`;

    if (g.enemyHp <= 0) {
      finishBattle(true);
      return;
    }

    render();
  }

  function endTurn() {
    if (g.finished) return;

    // Discard remaining hand
    g.discardPile.push(...g.hand);
    g.hand = [];

    // Enemy action
    g.enemyBlock = 0;
    const intent = ir.enemy.pattern[g.patternIdx % ir.enemy.pattern.length];
    g.patternIdx += 1;

    let msg = `${ir.enemy.name} の ${intent.label}！`;
    if (intent.type === "attack" || intent.type === "defend_attack") {
      const raw = intent.type === "attack" ? intent.value : intent.damage;
      let dmg = raw;
      const blocked = Math.min(g.playerBlock, dmg);
      g.playerBlock -= blocked;
      dmg -= blocked;
      g.playerHp = Math.max(0, g.playerHp - dmg);
      if (dmg > 0) {
        shake(el.playerPanel);
        playTone(130, 0.22, "square", 0.12);
      } else {
        playTone(520, 0.12, "sine", 0.1);
      }
      msg += ` (${dmg} ダメージ${blocked > 0 ? ` / ${blocked} ブロック` : ""})`;
    }
    if (intent.block) {
      g.enemyBlock += intent.block;
      msg += ` [敵ブロック +${intent.block}]`;
    }

    if (g.playerHp <= 0) {
      el.voiceBubble.textContent = msg;
      finishBattle(false);
      return;
    }

    // Start next player turn
    g.turn += 1;
    g.playerBlock = 0;
    g.energy = g.maxEnergy;
    drawCards(ir.player.draw_per_turn);
    el.voiceBubble.textContent = msg;
    render();
  }

  function finishBattle(victory) {
    g.finished = true;
    render();
    el.resultTitle.textContent = victory ? "VICTORY! 🎉" : "DEFEATED...";
    el.resultDesc.textContent = victory
      ? `${g.turn} ターンで「${ir.enemy.name}」を撃破しました！`
      : `「${ir.enemy.name}」に敗北しました。もう一度挑戦しましょう！`;
    el.resultOverlay.classList.remove("hidden");
    playTone(victory ? 784 : 165, 0.35, "triangle", 0.15);
  }

  function render() {
    el.playerHpBar.style.width = `${(g.playerHp / g.playerMaxHp) * 100}%`;
    el.playerHpText.textContent = `${g.playerHp} / ${g.playerMaxHp}`;
    el.playerBlock.textContent = g.playerBlock;
    el.playerEnergy.textContent = `${g.energy} / ${g.maxEnergy}`;

    el.enemyHpBar.style.width = `${(g.enemyHp / g.enemyMaxHp) * 100}%`;
    el.enemyHpText.textContent = `${g.enemyHp} / ${g.enemyMaxHp}`;
    el.enemyBlock.textContent = g.enemyBlock;

    const next = ir.enemy.pattern[g.patternIdx % ir.enemy.pattern.length];
    el.enemyIntent.textContent = next.type === "attack"
      ? `Next: ⚔️ ${next.value}`
      : `Next: ⚔️ ${next.damage} + 🛡️ ${next.block}`;

    el.turnBadge.textContent = `TURN ${g.turn}`;
    el.drawCount.textContent = g.drawPile.length;
    el.discardCount.textContent = g.discardPile.length;

    el.handCards.innerHTML = "";
    g.hand.forEach((cardId, idx) => {
      const card = ir.cards[cardId];
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = "play-card";
      btn.style.setProperty("--card-color", card.color || "#7c9cff");
      btn.disabled = g.finished || card.cost > g.energy;
      btn.innerHTML = `
        <div class="card-header">
          <span class="card-name"></span>
          <span class="card-cost">${card.cost}</span>
        </div>
        <div class="card-art">${card.icon || "✨"}</div>
        <div class="card-desc"></div>
      `;
      btn.querySelector(".card-name").textContent = card.name;
      btn.querySelector(".card-desc").textContent = card.desc;
      btn.addEventListener("click", () => playCard(idx));
      el.handCards.appendChild(btn);
    });
  }

  el.btnEndTurn.addEventListener("click", endTurn);
  el.btnReset.addEventListener("click", startBattle);
  el.btnPlayAgain.addEventListener("click", startBattle);

  fetch(irUrl)
    .then((r) => {
      if (!r.ok) throw new Error(`HTTP ${r.status}`);
      return r.json();
    })
    .then((data) => {
      ir = data;
      document.title = ir.project.title;
      el.title.textContent = ir.project.title;
      el.playerName.textContent = ir.player.name;
      el.enemyName.textContent = ir.enemy.name;
      startBattle();
    })
    .catch((err) => {
      el.voiceBubble.textContent = `Load error: ${err.message}`;
    });
})();
