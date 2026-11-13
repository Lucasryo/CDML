// CDML v5 "Painel vivo" · camada de movimento sem React, para o Blazor Server chamar por JS interop
// (await JS.InvokeVoidAsync("cdmlMovimento.<função>", ...)). Mesmos tempos e curvas do protótipo; tudo vai a 0 com
// prefers-reduced-motion ou [data-movimento="reduzido"]. Nada em laço.
import { animate, stagger } from "motion";
import { Trilha, type EstadoTrilha } from "../../src/trilha/trilha";

const raiz = document.documentElement;
const reduz = () => matchMedia("(prefers-reduced-motion: reduce)").matches || raiz.dataset.movimento === "reduzido";
/** Tempo lido do CSS (--mov-*): uma fonte só, o arquivo de tokens. */
const seg = (nome: string) => { const v = getComputedStyle(raiz).getPropertyValue(nome).trim(); return v.endsWith("ms") ? parseFloat(v) / 1000 : parseFloat(v) || 0; };
const CURVA = { padrao: [0.2, 0, 0, 1], entrada: [0, 0, 0, 1], saida: [0.3, 0, 1, 1], dado: [0.16, 1, 0.3, 1] } as const;
const brl = (v: number) => v.toLocaleString("pt-BR", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

function primeiraVez(chave: string) {
  if (reduz()) return false;
  const k = "cdml-v5:" + chave;
  try { if (sessionStorage.getItem(k)) return false; sessionStorage.setItem(k, "1"); } catch { /* anima nesta carga */ }
  return true;
}

/** Cartões do Painel entram subindo 8 px, um após o outro (200 ms cada, 40 ms entre eles), uma vez por sessão. */
export function entrarCartoes(sel = "[data-entra]") {
  if (!primeiraVez("entrada-painel")) return;
  animate(sel, { opacity: [0, 1], y: [8, 0] }, { duration: seg("--mov-200"), ease: CURVA.entrada, delay: stagger(seg("--mov-escalonar") || 0.04) });
}

/** Número grande conta até o valor. 1ª vez da sessão com `chave`: 800 ms; depois, mudança por ação: 160 ms. */
export function contar(el: HTMLElement, de: number, ate: number, chave?: string) {
  const int = el.querySelector(".valor__int"), cent = el.querySelector(".valor__cent");
  const escreve = (v: number) => { const [i, c] = brl(Math.abs(v)).split(","); if (int) int.textContent = i; if (cent) cent.textContent = "," + c; };
  const dado = chave ? primeiraVez(chave) : false;
  if (reduz()) { escreve(ate); return; }
  animate(dado ? 0 : de, ate, { duration: dado ? seg("--mov-800") : seg("--mov-160"), ease: CURVA.dado, onUpdate: escreve });
}

/** Gráfico do herói desenha até hoje (800 ms) abrindo um recorte; o selo "abaixo" aparece no fim (160 ms). */
export function desenharGrafico(recorte: SVGRectElement, larguraFinal: number, selo?: HTMLElement) {
  if (!primeiraVez("grafico")) { recorte.setAttribute("width", String(larguraFinal)); return; }
  animate(recorte, { width: [0, larguraFinal] } as any, { duration: seg("--mov-800"), ease: CURVA.dado });
  if (selo) animate(selo, { opacity: [0, 1], scale: [0.9, 1] }, { duration: seg("--mov-160"), delay: seg("--mov-800"), ease: CURVA.entrada });
}

/** Rosca abre as fatias em sequência, 800 ms no total. Cada <circle> traz data-len e data-ini (em unidades do traço). */
export function abrirRosca(sel = ".rosca__fatia", circunferencia: number) {
  const fatias = Array.from(document.querySelectorAll<SVGCircleElement>(sel));
  const vez = primeiraVez("rosca");
  for (const f of fatias) {
    const len = parseFloat(f.dataset.len || "0"), ini = parseFloat(f.dataset.ini || "0");
    if (!vez) { f.style.strokeDasharray = `${len} ${circunferencia}`; continue; }
    const d = seg("--mov-800");
    animate(f, { strokeDasharray: [`0 ${circunferencia}`, `${len} ${circunferencia}`] } as any, { duration: d * (len / circunferencia), delay: d * (ini / circunferencia), ease: "linear" });
  }
}

/** Pop-out sai do item que o chamou: 160 ms entrando, 120 ms saindo. O Blazor só liga/desliga o elemento. */
export function abrirPopout(el: HTMLElement, origem = "top left") {
  el.style.transformOrigin = origem;
  if (reduz()) return;
  animate(el, { opacity: [0, 1], scale: [0.96, 1] }, { duration: seg("--mov-160"), ease: CURVA.entrada });
}
export function fecharPopout(el: HTMLElement) {
  if (reduz()) return Promise.resolve();
  return animate(el, { opacity: [1, 0], scale: [1, 0.98] }, { duration: seg("--mov-120"), ease: CURVA.saida }).finished;
}

/** Linha expande no lugar (200 ms): mede a altura natural e anima de 0 até ela; depois solta em auto. */
export async function expandir(detalhe: HTMLElement) {
  if (reduz()) return;
  const alvo = detalhe.scrollHeight;
  detalhe.style.overflow = "hidden";
  await animate(detalhe, { height: [0, alvo], opacity: [0, 1] } as any, { duration: seg("--mov-200"), ease: CURVA.padrao }).finished;
  detalhe.style.height = "";
}
export function recolher(detalhe: HTMLElement) {
  if (reduz()) return Promise.resolve();
  detalhe.style.overflow = "hidden";
  return animate(detalhe, { height: [detalhe.offsetHeight, 0], opacity: [1, 0] } as any, { duration: seg("--mov-120"), ease: CURVA.saida }).finished;
}

// ---------- FLIP: a linha que muda de lugar depois de registrar (novo vencimento) ----------
const posicoes = new Map<string, number>();
/** Antes do StateHasChanged: guarda o topo de cada linha [data-chave]. */
export function medir(sel = "[data-chave]") {
  posicoes.clear();
  document.querySelectorAll<HTMLElement>(sel).forEach((el) => posicoes.set(el.dataset.chave!, el.getBoundingClientRect().top));
}
/** No OnAfterRenderAsync seguinte: cada linha desliza do lugar antigo ao novo (200 ms). */
export function deslizar(sel = "[data-chave]") {
  if (reduz()) return;
  document.querySelectorAll<HTMLElement>(sel).forEach((el) => {
    const antes = posicoes.get(el.dataset.chave!);
    if (antes === undefined) return;
    const dy = antes - el.getBoundingClientRect().top;
    if (Math.abs(dy) > 0.5) animate(el, { y: [dy, 0] }, { duration: seg("--mov-200"), ease: CURVA.padrao });
  });
}

/** Barra do título acompanha o valor digitado (120 ms), no navegador, sem ida ao servidor a cada tecla. */
export function barraDoTitulo(el: HTMLElement, porcento: number) {
  if (reduz()) { el.style.width = porcento + "%"; return; }
  animate(el, { width: porcento + "%" }, { duration: seg("--mov-120"), ease: CURVA.padrao });
}

/** Registrar: ✓ se desenha no botão (160 ms). Devolve quando terminar, para o Blazor fechar o pop-out e atualizar a linha. */
export async function confirmar(botao: HTMLElement) {
  const traco = botao.querySelector<SVGPathElement>("[data-check]");
  if (!traco || reduz()) return;
  await animate(traco, { pathLength: [0, 1] } as any, { duration: seg("--mov-160"), ease: CURVA.padrao }).finished;
}

/** Abas-pílula e chips-resumo: o fundo desliza para a escolhida (200 ms). */
export function moverFundo(fundo: HTMLElement, alvo: HTMLElement) {
  const pai = (fundo.offsetParent as HTMLElement | null)?.getBoundingClientRect() ?? { left: 0, top: 0 };
  const r = alvo.getBoundingClientRect();
  const fim = { x: r.left - pai.left, y: r.top - pai.top, width: r.width, height: r.height };
  if (reduz()) { Object.assign(fundo.style, { transform: `translate(${fim.x}px, ${fim.y}px)`, width: fim.width + "px", height: fim.height + "px" }); return; }
  animate(fundo, fim, { duration: seg("--mov-200"), ease: CURVA.padrao });
}

// ---------- Trilha viva: o mesmo componente do protótipo (src/trilha/trilha.ts) ----------
// No Blazor: var id = await JS.InvokeAsync<int>("cdmlTrilha.criar", elemento, DotNetObjectReference.Create(this));
//            await JS.InvokeVoidAsync("cdmlTrilha.definir", id, estado);   // a cada mudança de estado vinda do servidor
//            [JSInvokable] Task AoAgir(string acao, string etapa) / AoAbrir(string? etapa)
interface RefDotNet { invokeMethodAsync(metodo: string, ...args: unknown[]): Promise<unknown> }
const trilhas = new Map<number, Trilha>();
let proxima = 1;
(window as any).cdmlTrilha = {
  criar(el: HTMLElement, ref: RefDotNet) {
    const id = proxima++;
    const viva = el.parentElement?.querySelector<HTMLElement>("[data-trilha-aviso]");
    trilhas.set(id, new Trilha(el, {
      focar: true,
      aoAgir: (acao, etapa) => { ref.invokeMethodAsync("AoAgir", acao, etapa); },
      aoAbrir: (etapa) => { ref.invokeMethodAsync("AoAbrir", etapa); },
      aoFechar: () => { ref.invokeMethodAsync("AoFechar"); },
      anunciar: (t) => { if (viva) viva.textContent = t; },
    }));
    return id;
  },
  definir(id: number, estado: EstadoTrilha) { trilhas.get(id)?.definir(estado); },
  destruir(id: number) { trilhas.get(id)?.destruir(); trilhas.delete(id); },
};

(window as any).cdmlMovimento = { entrarCartoes, contar, desenharGrafico, abrirRosca, abrirPopout, fecharPopout, expandir, recolher, medir, deslizar, barraDoTitulo, confirmar, moverFundo };

// ---------- Faturamento F1 (window.cdmlFaturamento) ----------
// O servidor decide (conferência, número já usado, baixa, Desfazer); o navegador só move, cola, foca e lê teclas.
// No Blazor: await JS.InvokeVoidAsync("cdmlFaturamento.<função>", ...). Tudo vai a 0 com reduzir movimento.
const arcos = new Map<HTMLElement, { stop(): void }>();
/** Arco do lote: gira SÓ enquanto a gravação do lote roda (volta de 800 ms, linear). Nunca na trilha da guia nem na baixa de uma guia. */
export function girarArco(el: HTMLElement) {
  if (reduz() || arcos.has(el)) return;
  arcos.set(el, animate(el, { rotate: [0, 360] }, { duration: seg("--mov-800"), ease: "linear", repeat: Infinity }));
}
/** Chamar quando a resposta da gravação chegar (sucesso ou falha). */
export function pararArco(el: HTMLElement) { arcos.get(el)?.stop(); arcos.delete(el); el.style.transform = ""; }

/** Baixa na linha: ✓ se desenha dentro do campo do número (160 ms). Devolve quando terminar; então o Blazor muda a guia de grupo. */
export async function marcarCampo(campo: HTMLElement) {
  const traco = campo.querySelector<SVGPathElement>("[data-check]");
  if (!traco || reduz()) return;
  await animate(traco, { pathLength: [0, 1] } as any, { duration: seg("--mov-160"), ease: CURVA.padrao }).finished;
}

/** Lote, depois da resposta: cada linha ganha ✓ uma após a outra (200 ms cada, 40 ms entre elas). */
export async function confirmarLote(lote: HTMLElement) {
  const tracos = Array.from(lote.querySelectorAll<SVGPathElement>("[data-check]"));
  if (!tracos.length || reduz()) return;
  await animate(tracos, { pathLength: [0, 1] } as any, { duration: seg("--mov-200"), delay: stagger(seg("--mov-escalonar")), ease: CURVA.padrao }).finished;
}

/** Colagem da coluna do portal: quebra por linha, tab ou ponto e vírgula; tira espaços e pontos.
 *  Só distribui quando a quantidade bate com as guias a partir do campo; senão devolve numeros = null (nada é distribuído). */
export function lerColagem(texto: string, restantes: number) {
  const numeros = texto.split(/\r?\n|\t|;/).map((x) => x.replace(/[\s.]/g, "")).filter(Boolean);
  return { quantidade: numeros.length, numeros: numeros.length === restantes ? numeros : null };
}
/** Liga a colagem nos campos [data-lote-campo] (na ordem da lista). Chama AoColar(indice, numeros) ou AoColarSobra(quantidade). */
export function ligarColagem(lote: HTMLElement, ref: RefDotNet) {
  lote.addEventListener("paste", (e) => {
    const campos = Array.from(lote.querySelectorAll<HTMLInputElement>("[data-lote-campo]"));
    const i = campos.indexOf(e.target as HTMLInputElement);
    const texto = e.clipboardData?.getData("text") ?? "";
    if (i < 0 || lerColagem(texto, 0).quantidade < 2) return; // um número só: colagem normal do navegador
    e.preventDefault();
    const r = lerColagem(texto, campos.length - i);
    if (r.numeros) ref.invokeMethodAsync("AoColar", i, r.numeros); else ref.invokeMethodAsync("AoColarSobra", r.quantidade);
  });
}

/** Depois de baixar: foco na próxima guia pronta da lista (li[data-acao="Baixar"]) que não foi baixada agora. */
export function focarProxima(lista: HTMLElement, baixadas: string[] = []) {
  setTimeout(() => {
    const itens = Array.from(lista.querySelectorAll<HTMLElement>("li[data-guia]"));
    const prox = itens.find((li) => li.dataset.acao === "Baixar" && !baixadas.includes(li.dataset.guia!));
    (prox ?? itens[0])?.querySelector<HTMLElement>(".titulo__nome")?.focus({ preventScroll: true });
  }, reduz() ? 0 : seg("--mov-160") * 1000 + 50);
}

/** Teclado da lista de guias: j/k e setas andam (no navegador); B baixa, R resolve, x marca para o lote, N abre a nova guia (no servidor: AoTecla(tecla, guiaId)). */
export function ligarTeclas(lista: HTMLElement, ref: RefDotNet) {
  lista.addEventListener("keydown", (e) => {
    const li = (e.target as HTMLElement).closest<HTMLElement>("li[data-guia]");
    if (!li || /INPUT|SELECT|TEXTAREA/.test((e.target as HTMLElement).tagName)) return;
    const itens = Array.from(lista.querySelectorAll<HTMLElement>("li[data-guia]"));
    const i = itens.indexOf(li);
    const ir = (j: number) => { e.preventDefault(); itens[j]?.querySelector<HTMLElement>(".titulo__nome")?.focus(); };
    const k = e.key.toLowerCase();
    if ((k === "j" || e.key === "ArrowDown") && i < itens.length - 1) ir(i + 1);
    else if ((k === "k" || e.key === "ArrowUp") && i > 0) ir(i - 1);
    else if ((k === "b" && li.dataset.acao === "Baixar") || (k === "r" && li.dataset.acao === "Resolver") || (k === "x" && li.dataset.acao === "Baixar")) { e.preventDefault(); ref.invokeMethodAsync("AoTecla", k, li.dataset.guia); }
  });
  addEventListener("keydown", (e) => {
    const a = document.activeElement as HTMLElement | null;
    if (e.key.toLowerCase() === "n" && !e.ctrlKey && !e.metaKey && !(a && /INPUT|SELECT|TEXTAREA/.test(a.tagName))) { e.preventDefault(); ref.invokeMethodAsync("AoTecla", "n", null); }
  });
}

(window as any).cdmlFaturamento = { girarArco, pararArco, marcarCampo, confirmarLote, lerColagem, ligarColagem, focarProxima, ligarTeclas };
