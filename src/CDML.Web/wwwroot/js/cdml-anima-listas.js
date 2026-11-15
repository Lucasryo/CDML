// CDML · movimento das listas, do painel ao lado e da confirmação (catálogo aprovado: L1–L4, P2, F1–F3).
// JS puro com a Web Animations API, em window.cdmlAnima.listas. Tempos e curvas vêm SÓ dos tokens (--mov-*, --curva-*):
// "reduzir movimento" zera os tempos em tokens.css e tudo aqui vira estado final na hora.
//
// Regra com o Blazor: o JS anima e devolve o elemento ao estado que o Blazor desenhou (cancela as animações com fill).
// O que sai da tela é tirado pelo Blazor; aqui ele só sai bonito antes. Peças "fantasma" (o conteúdo velho do painel,
// a frase de erro que saiu, o texto velho do selo) são cópias soltas, marcadas com data-anima-fantasma e aria-hidden,
// que o Blazor não conhece e que somem sozinhas ao fim do movimento.
//
// Chamados pelo Blazor (IJSRuntime):           Ligados sozinhos (observador do DOM, sem ida ao servidor):
//   sair(raiz, chaves)      L1                    L3  selo que troca de texto/tipo no mesmo elemento ([data-selo])
//   entrar(raiz, chaves)    L2                    P2  painel ao lado que troca de registro ([data-painel-troca])
//   cascata(raiz, seletor)  L4                    F2  frase de erro do campo ([data-erro-campo]) e o ✓ do campo-baixa
//   encaixar(seletorDoPar)  F3                    F1  é CSS puro (Botao.razor): arco girando e ✓ desenhado
//   esperar(token)          pausa do tamanho de um token (0 com reduzir movimento)
(() => {
  "use strict";
  const raiz = document.documentElement;
  const css = () => getComputedStyle(raiz);
  /** Duração de um token em ms (0 com reduzir movimento, que zera os tokens). */
  const tempo = (nome) => {
    const v = css().getPropertyValue(nome).trim();
    const n = parseFloat(v);
    if (Number.isNaN(n)) return 0;
    return v.endsWith("ms") ? n : v.endsWith("s") ? n * 1000 : n;
  };
  const curva = (nome) => css().getPropertyValue(nome).trim() || "ease";
  /** Medida de um token (--esp-16 → 16). */
  const medida = (nome) => parseFloat(css().getPropertyValue(nome)) || 0;
  const cor = (nome) => css().getPropertyValue(nome).trim();

  /** Uma animação com tempo e curva de token. Devolve a animação quando termina (null se não houve: tempo zero). */
  const anima = (el, quadros, nomeTempo, nomeCurva, extra = {}) => {
    const d = tempo(nomeTempo);
    if (!d || !el || !el.animate) return Promise.resolve(null);
    const a = el.animate(quadros, { duration: d, easing: curva(nomeCurva), fill: "both", ...extra });
    return a.finished.then(() => a, () => null);
  };
  const soltar = (el) => { if (el && el.getAnimations) el.getAnimations().forEach((a) => a.cancel()); };
  const pausa = (ms) => new Promise((r) => setTimeout(r, ms));
  const elemento = (alvo) => (typeof alvo === "string" ? document.querySelector(alvo) : alvo) || null;
  const linhas = (raizEl, chaves) =>
    (chaves || []).map((k) => raizEl.querySelector(`[data-chave="${CSS.escape(String(k))}"]`)).filter(Boolean);
  const fantasma = (el) => {
    el.setAttribute("data-anima-fantasma", "");
    el.setAttribute("aria-hidden", "true");
    el.removeAttribute("id");
    el.querySelectorAll("[id]").forEach((x) => x.removeAttribute("id"));
    el.querySelectorAll("a, button, input, select, textarea, [tabindex]").forEach((x) => x.setAttribute("tabindex", "-1"));
    return el;
  };
  const ehFantasma = (n) => n.nodeType === 1 && n.hasAttribute("data-anima-fantasma");

  /**
   * Segura o estado final de quem saiu (fill) até o Blazor redesenhar aquele pedaço; se o Blazor não tirar o elemento
   * (a ação não o tirou da lista, afinal), ele volta ao normal: nada some sem o servidor ter tirado.
   */
  const segurarAteRedesenhar = (el, devolver) => {
    const pai = el.parentNode;
    if (!pai) return;
    let feito = false;
    const fim = () => {
      if (feito) return;
      feito = true;
      obs.disconnect();
      clearTimeout(limite);
      if (el.isConnected) devolver();
    };
    const obs = new MutationObserver(() => fim());
    obs.observe(pai, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ["class", "data-chave", "aria-selected"] });
    const limite = setTimeout(fim, tempo("--mov-espera") * 2);
  };

  // ───────────────────────── L1 · o resolvido sai da fila ─────────────────────────
  /**
   * As linhas [data-chave] de `raiz` cujas chaves estão em `chaves` deslizam e somem (160 ms, curva de saída) e a lista
   * fecha o espaço (200 ms). Chamar DEPOIS que o servidor confirmou e ANTES de desenhar a lista nova.
   */
  async function sair(alvo, chaves) {
    const r = elemento(alvo);
    if (!r) return;
    const els = linhas(r, chaves);
    if (!els.length || !tempo("--mov-160")) return;
    const d = medida("--esp-16");
    await Promise.all(els.map((el) => anima(el, [{ opacity: 1, transform: "translateX(0)" }, { opacity: 0, transform: `translateX(${d}px)` }], "--mov-160", "--curva-saida")));
    await Promise.all(els.map((el) => fecharEspaco(el)));
  }

  async function fecharEspaco(el) {
    el.setAttribute("data-anima-saindo", "");
    if (el.tagName === "TR") {
      // Linha de tabela não encolhe por altura: some, e as de baixo sobem do lugar antigo (FLIP, 200 ms).
      const h = el.getBoundingClientRect().height;
      const abaixo = [];
      for (let s = el.nextElementSibling; s; s = s.nextElementSibling) abaixo.push(s);
      el.setAttribute("data-anima-oculta", "");
      await Promise.all(abaixo.map((s) => anima(s, [{ transform: `translateY(${h}px)` }, { transform: "translateY(0)" }], "--mov-200", "--curva-padrao").then(() => soltar(s))));
      segurarAteRedesenhar(el, () => { el.removeAttribute("data-anima-oculta"); el.removeAttribute("data-anima-saindo"); soltar(el); });
      return;
    }
    const cs = getComputedStyle(el);
    const h = el.getBoundingClientRect().height;
    await anima(el, [
      { height: `${h}px`, minHeight: `${h}px`, paddingTop: cs.paddingTop, paddingBottom: cs.paddingBottom, borderBottomWidth: cs.borderBottomWidth, marginTop: cs.marginTop, marginBottom: cs.marginBottom },
      { height: "0px", minHeight: "0px", paddingTop: "0px", paddingBottom: "0px", borderBottomWidth: "0px", marginTop: "0px", marginBottom: "0px" },
    ], "--mov-200", "--curva-padrao");
    segurarAteRedesenhar(el, () => {
      el.removeAttribute("data-anima-saindo");
      el.querySelectorAll("[data-anima-fantasma]").forEach((f) => f.remove());
      soltar(el);
    });
  }

  // ───────────────────────── L2 · o que é novo se acende ─────────────────────────
  /** As linhas novas entram abrindo espaço (200 ms) e ficam em lagoa clara, apagando em 800 ms. Chamar depois de desenhar. */
  async function entrar(alvo, chaves) {
    const r = elemento(alvo);
    if (!r) return;
    const els = linhas(r, chaves);
    if (!els.length || !tempo("--mov-200")) return;
    const clara = cor("--cor-acao-suave");
    await Promise.all(els.map(async (el) => {
      if (el.tagName === "TR") {
        await anima(el, [{ opacity: 0, transform: `translateY(${-medida("--desloca-8")}px)` }, { opacity: 1, transform: "translateY(0)" }], "--mov-200", "--curva-entrada");
        soltar(el);
        const celulas = Array.from(el.children);
        await Promise.all(celulas.map((c) => anima(c, [{ backgroundColor: clara }, { backgroundColor: "transparent" }], "--mov-800", "--curva-dado", { delay: tempo("--mov-200") * 2 }).then(() => soltar(c))));
        return;
      }
      const h = el.getBoundingClientRect().height;
      el.setAttribute("data-anima-abrindo", "");
      await anima(el, [{ height: "0px", minHeight: "0px", opacity: 0 }, { height: `${h}px`, minHeight: `${h}px`, opacity: 1 }], "--mov-200", "--curva-entrada");
      el.removeAttribute("data-anima-abrindo");
      soltar(el);
      await anima(el, [{ backgroundColor: clara }, { backgroundColor: "transparent" }], "--mov-800", "--curva-dado", { delay: tempo("--mov-200") * 2 });
      soltar(el);
    }));
  }

  // ───────────────────────── L4 · o lote confirma linha a linha ─────────────────────────
  const SVG = "http://www.w3.org/2000/svg";
  /** A marca redonda com ✓ (a mesma da Trilha viva), para a linha que não tem sinal de certo próprio. */
  function marcaNova() {
    const s = document.createElementNS(SVG, "svg");
    s.setAttribute("viewBox", "0 0 20 20");
    s.setAttribute("class", "anima-marca");
    s.innerHTML = '<circle cx="10" cy="10" r="9.5"/><path d="M6 10.2l2.6 2.6 5.2-5.6"/>';
    return fantasma(s);
  }

  /** Desenha o traço de um ✓ (160 ms) e devolve o traço ao estilo do CSS no fim. */
  async function desenhar(traco, nomeTempo = "--mov-160") {
    if (!traco || !traco.getTotalLength || !tempo(nomeTempo)) return;
    const n = traco.getTotalLength();
    traco.style.strokeDasharray = String(n);
    await anima(traco, [{ strokeDashoffset: n }, { strokeDashoffset: 0 }], nomeTempo, "--curva-entrada");
    soltar(traco);
    traco.style.strokeDasharray = "";
  }

  /**
   * Depois da resposta do servidor, o ✓ entra em cada linha (seletor dentro de `raiz`), uma depois da outra (40 ms entre
   * elas, mola de 160 ms). Usa o ✓ da própria linha ([data-check]) quando ela tem; senão, uma marca solta no
   * [data-cascata-marca] da linha (ou no fim dela). O selo da linha, se houver, aparece junto (120 ms).
   */
  async function cascata(alvo, seletor) {
    const r = elemento(alvo);
    if (!r) return;
    const els = Array.from(r.querySelectorAll(seletor));
    if (!els.length || !tempo("--mov-160")) return;
    const passo = tempo("--mov-escalonar");
    await Promise.all(els.map(async (li, i) => {
      await pausa(i * passo);
      let traco = li.querySelector("[data-check]");
      let marca = traco ? traco.closest("svg") : null;
      if (!marca) {
        // Marca solta: fica o bastante para ser vista (a linha costuma sair logo em seguida, L1) e depois apaga sozinha.
        const solta = marcaNova();
        (li.querySelector("[data-cascata-marca]") || li).appendChild(solta);
        setTimeout(() => anima(solta, [{ opacity: 1 }, { opacity: 0 }], "--mov-120", "--curva-saida").then(() => solta.remove()), tempo("--mov-espera"));
        marca = solta;
        traco = marca.querySelector("path");
      }
      const selo = li.querySelector(".selo");
      await Promise.all([
        anima(marca, [{ transform: "scale(0.6)", opacity: 0 }, { transform: "scale(1)", opacity: 1 }], "--mov-160", "--curva-mola").then(() => soltar(marca)),
        desenhar(traco),
        selo ? anima(selo, [{ opacity: 0 }, { opacity: 1 }], "--mov-120", "--curva-entrada").then(() => soltar(selo)) : null,
      ]);
    }));
  }

  // ───────────────────────── F3 · o par se encaixa ─────────────────────────
  /**
   * Conciliação: o par confirmado (li.par já desenhado como conciliado) ganha o fio entre a linha do extrato e o
   * lançamento (320 ms), o ✓ no meio (mola de 160 ms) e o selo "Conciliado" aparece (200 ms). O fio fica até o par sair.
   */
  async function encaixar(alvo) {
    const par = elemento(alvo);
    if (!par || !tempo("--mov-320")) return;
    const lados = par.querySelectorAll(".par__lado");
    const meio = par.querySelector(".par__meio");
    if (lados.length < 2 || !meio) return;
    const rp = par.getBoundingClientRect(), r1 = lados[0].getBoundingClientRect(), r2 = lados[lados.length - 1].getBoundingClientRect();
    const x1 = r1.right - rp.left, x2 = r2.left - rp.left, w = Math.max(x2 - x1, 0), y = r1.top - rp.top + r1.height / 2;
    const alto = medida("--controle-24");
    const s = fantasma(document.createElementNS(SVG, "svg"));
    s.setAttribute("class", "anima-encaixe");
    s.setAttribute("viewBox", `0 0 ${w} ${alto}`);
    Object.assign(s.style, { left: `${x1}px`, top: `${y - alto / 2}px`, width: `${w}px`, height: `${alto}px` });
    const c = w / 2, raio = alto / 2 - 2;
    s.innerHTML = `<line x1="2" y1="${alto / 2}" x2="${w - 2}" y2="${alto / 2}"/><circle cx="${c}" cy="${alto / 2}" r="${raio}"/>`
      + `<path d="M${c - 4} ${alto / 2 + 0.2}l2.6 2.6 5-5.4"/>`;
    par.setAttribute("data-anima-encaixe", "");
    par.appendChild(s);
    const filhos = Array.from(meio.children);
    const linha = s.querySelector("line"), circulo = s.querySelector("circle"), traco = s.querySelector("path");
    circulo.style.opacity = "0"; traco.style.opacity = "0";
    filhos.forEach((f) => anima(f, [{ opacity: 1 }, { opacity: 0 }], "--mov-120", "--curva-saida"));
    const comprimento = Math.max(w - 4, 0);
    linha.style.strokeDasharray = String(comprimento);
    await anima(linha, [{ strokeDashoffset: comprimento }, { strokeDashoffset: 0 }], "--mov-320", "--curva-entrada");
    circulo.style.opacity = ""; traco.style.opacity = "";
    await anima(circulo, [{ transform: "scale(0)" }, { transform: "scale(1)" }], "--mov-160", "--curva-mola");
    // O par vira "Conciliado": o fio sai do caminho, o meio (selo novo) volta, subindo 4 px.
    anima(s, [{ opacity: 1 }, { opacity: 0 }], "--mov-120", "--curva-saida");
    const selo = meio.querySelector(".selo");
    await Promise.all(filhos.map((f) => {
      soltar(f);
      return f === selo
        ? anima(f, [{ opacity: 0, transform: `translateY(${medida("--esp-4")}px)` }, { opacity: 1, transform: "translateY(0)" }], "--mov-200", "--curva-entrada").then(() => soltar(f))
        : anima(f, [{ opacity: 0 }, { opacity: 1 }], "--mov-200", "--curva-entrada").then(() => soltar(f));
    }));
  }

  /** Pausa do tamanho de um token (para a pessoa ver o "feito" antes de a tela mudar). Zero com reduzir movimento. */
  const esperar = (nome) => pausa(tempo(nome || "--mov-320"));

  // ───────────────────────── Observador: L3, P2 e F2 ─────────────────────────

  /** L3: o selo troca de texto ou de tipo no MESMO elemento. Fade cruzado do texto (120 ms), largura acompanha (160 ms). */
  const semMudou = (c) => (c || "").split(/\s+/).filter((x) => x && x !== "selo--mudou").sort().join(" ");
  function trocarSelo(el, textoAntigo, classeAntiga) {
    if (!tempo("--mov-120") || el.hasAttribute("data-anima-selo")) return;
    const textoNovo = el.textContent, classeNova = el.className;
    if (textoAntigo === textoNovo && semMudou(classeAntiga) === semMudou(classeNova)) return;
    const w1 = el.getBoundingClientRect().width;
    const velho = fantasma(el.cloneNode(false));
    velho.removeAttribute("data-selo");
    velho.className = classeAntiga;
    velho.textContent = textoAntigo;
    Object.assign(velho.style, { position: "absolute", visibility: "hidden" });
    el.parentNode.insertBefore(velho, el.nextSibling);
    const w0 = velho.getBoundingClientRect().width;
    velho.style.visibility = "";
    el.setAttribute("data-anima-selo", "");
    el.appendChild(velho);   // por cima do selo novo, no mesmo lugar (CSS: inset 0)
    const corFinal = getComputedStyle(el).color;
    Promise.all([
      anima(velho, [{ opacity: 1 }, { opacity: 0 }], "--mov-120", "--curva-saida").then(() => velho.remove()),
      anima(el, [{ width: `${w0}px` }, { width: `${w1}px` }], "--mov-160", "--curva-padrao", { delay: tempo("--mov-120") }),
      anima(el, [{ color: "transparent" }, { color: corFinal }], "--mov-120", "--curva-padrao", { delay: tempo("--mov-120") }),
    ]).then(() => { soltar(el); el.removeAttribute("data-anima-selo"); velho.remove(); });
  }

  /** P2: o painel ao lado troca de registro sem piscar: o conteúdo sai (120 ms) e o novo entra (160 ms), 8 px na direção da troca. */
  const atual = new WeakMap();
  function direcao(raizTroca, de, para) {
    const chaves = Array.from(raizTroca.querySelectorAll("[data-chave]")).filter((x) => !x.closest("[data-detalhe]")).map((x) => x.getAttribute("data-chave"));
    const a = chaves.indexOf(de), b = chaves.indexOf(para);
    return a < 0 || b < 0 ? 1 : b >= a ? 1 : -1;
  }
  function trocarPainel(raizTroca, antigo, novo) {
    if (!tempo("--mov-160")) return;
    const d = medida("--desloca-8");
    if (!antigo) {   // do vazio para um registro: só entra
      anima(novo, [{ opacity: 0, transform: `translateY(${d}px)` }, { opacity: 1, transform: "translateY(0)" }], "--mov-160", "--curva-entrada").then(() => soltar(novo));
      return;
    }
    const dir = direcao(raizTroca, antigo.getAttribute("data-detalhe"), novo.getAttribute("data-detalhe"));
    const pai = novo.parentElement;
    const anterior = atual.get(pai);
    if (anterior) anterior.remove();
    const f = fantasma(antigo);
    Object.assign(f.style, { position: "absolute", top: `${novo.offsetTop}px`, left: `${novo.offsetLeft}px`, width: `${novo.offsetWidth}px`, margin: "0" });
    pai.appendChild(f);
    atual.set(pai, f);
    anima(f, [{ opacity: 1, transform: "translateY(0)" }, { opacity: 0, transform: `translateY(${-d * dir}px)` }], "--mov-120", "--curva-saida").then(() => { f.remove(); if (atual.get(pai) === f) atual.delete(pai); });
    anima(novo, [{ opacity: 0, transform: `translateY(${d * dir}px)` }, { opacity: 1, transform: "translateY(0)" }], "--mov-160", "--curva-entrada", { delay: tempo("--mov-120") }).then(() => soltar(novo));
  }
  const detalheEm = (n) => (n.nodeType !== 1 || ehFantasma(n) ? null : n.matches("[data-detalhe]") ? n : n.querySelector("[data-detalhe]"));

  /** F2: a frase de erro abre por altura (160 ms) e fecha do mesmo jeito quando some. Nada de tremer. */
  async function abrirAltura(el) {
    if (!tempo("--mov-160") || !el.isConnected) return;
    const h = el.getBoundingClientRect().height;
    if (!h) return;
    el.setAttribute("data-anima-abrindo", "");
    await anima(el, [{ height: "0px", opacity: 0 }, { height: `${h}px`, opacity: 1 }], "--mov-160", "--curva-entrada");
    el.removeAttribute("data-anima-abrindo");
    soltar(el);
  }
  async function fecharAltura(f, pai, depois) {
    if (!tempo("--mov-160") || !pai.isConnected) return;
    fantasma(f);
    pai.insertBefore(f, depois && depois.parentNode === pai ? depois : null);
    const h = f.getBoundingClientRect().height;
    f.setAttribute("data-anima-abrindo", "");
    await anima(f, [{ height: `${h}px`, opacity: 1 }, { height: "0px", opacity: 0 }], "--mov-160", "--curva-saida");
    f.remove();
  }

  function aoMudar(registros) {
    const selos = new Map();
    const paineis = new Map();
    for (const r of registros) {
      const alvo = r.target;
      // L3: guarda o PRIMEIRO valor velho de cada selo neste lote (texto e classe), na ordem em que vierem.
      const selo = (el) => { const s = selos.get(el) || {}; selos.set(el, s); return s; };
      if (r.type === "characterData") {
        const el = alvo.parentElement;
        if (el && el.hasAttribute("data-selo") && !ehFantasma(el)) { const s = selo(el); if (s.texto === undefined) s.texto = r.oldValue; }
        continue;
      }
      if (r.type === "attributes") {
        if (alvo.hasAttribute && alvo.hasAttribute("data-selo") && !ehFantasma(alvo)) { const s = selo(alvo); if (s.classe === undefined) s.classe = r.oldValue; }
        continue;
      }
      // childList
      if (alvo.nodeType !== 1 || ehFantasma(alvo) || alvo.closest("[data-anima-fantasma]")) continue;
      // L3: o selo que troca de texto às vezes ganha um nó de texto novo em vez de mudar o que tinha.
      if (alvo.hasAttribute("data-selo")) {
        const saiu = Array.from(r.removedNodes).filter((n) => n.nodeType === 3).map((n) => n.data).join("");
        if (saiu) { const s = selo(alvo); if (s.texto === undefined) s.texto = saiu; }
      }
      // P2
      const troca = alvo.closest("[data-painel-troca]");
      if (troca) {
        const p = paineis.get(troca) || { saiu: null, entrou: null };
        r.removedNodes.forEach((n) => { const d = detalheEm(n); if (d && !p.saiu) p.saiu = d; });
        r.addedNodes.forEach((n) => { const d = detalheEm(n); if (d) p.entrou = d; });
        paineis.set(troca, p);
      }
      // F2: frase de erro do Campo (o próprio <p> entra ou sai)
      r.addedNodes.forEach((n) => { if (n.nodeType === 1 && n.hasAttribute("data-erro-campo") && !ehFantasma(n)) abrirAltura(n); });
      r.removedNodes.forEach((n) => { if (n.nodeType === 1 && n.hasAttribute("data-erro-campo") && !ehFantasma(n)) fecharAltura(n, alvo, r.nextSibling); });
      // F2 no campo do número do portal: a frase do motor abre sob o campo; o ✓ se desenha quando fica certo.
      if (alvo.classList.contains("campo-baixa__sinal")) {
        const entrouTexto = Array.from(r.addedNodes).some((n) => n.nodeType === 3 && n.data.trim());
        const saiuTexto = Array.from(r.removedNodes).filter((n) => n.nodeType === 3 && n.data.trim());
        r.addedNodes.forEach((n) => { if (n.nodeType === 1) desenhar(n.querySelector("[data-check]")); });
        if (entrouTexto && !saiuTexto.length) abrirAltura(alvo);
        else if (saiuTexto.length && !entrouTexto && alvo.parentElement) {
          const f = document.createElement("span");
          f.className = "campo-baixa__sinal";
          f.textContent = saiuTexto.map((n) => n.data).join("");
          Object.assign(f.style, { gridColumn: "1 / -1", color: cor("--campo-baixa-texto-erro") || "" });
          fecharAltura(f, alvo.parentElement, null);
        }
      }
    }
    if (selos.size && selos.size <= 4) selos.forEach((s, el) => { if (el.isConnected) trocarSelo(el, s.texto ?? el.textContent, s.classe ?? el.className); });
    paineis.forEach((p, troca) => {
      if (!p.entrou || !p.entrou.isConnected) return;
      if (p.saiu && p.saiu.getAttribute("data-detalhe") === p.entrou.getAttribute("data-detalhe")) return;
      trocarPainel(troca, p.saiu, p.entrou);
    });
  }

  const observador = new MutationObserver(aoMudar);
  const ligar = () => {
    observador.observe(document.body, { childList: true, subtree: true, characterData: true, characterDataOldValue: true, attributes: true, attributeFilter: ["class"], attributeOldValue: true });
    raiz.setAttribute("data-anima-listas", "");
  };
  if (document.body) ligar(); else document.addEventListener("DOMContentLoaded", ligar);

  window.cdmlAnima = window.cdmlAnima || {};
  window.cdmlAnima.listas = { sair, entrar, cascata, encaixar, esperar, desenhar };
})();
