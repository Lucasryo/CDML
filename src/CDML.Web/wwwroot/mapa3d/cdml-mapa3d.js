// O mapa do corpo em 3D na tela do atendimento (dono, 20/11/2026). Módulo importado só quando a aba "Mapa do corpo" abre:
// baixa o modelo (.glb, BodyParts3D, CC BY-SA 2.1 JP) e o desenho (three.js, MIT) do próprio sistema, sem CDN, e liga o mapa
// ao componente Blazor. Sem WebGL ou com "reduzir movimento", fica a imagem parada e a lista continua funcionando.
let preparo = null;
const mapas = new Map();

function script(src) {
  return new Promise((ok, erro) => {
    const t = document.createElement('script');
    t.src = src; t.onload = ok; t.onerror = erro;
    document.head.appendChild(t);
  });
}

function base64(buffer) {
  const bytes = new Uint8Array(buffer); const partes = []; const passo = 0x8000;
  for (let i = 0; i < bytes.length; i += passo) partes.push(String.fromCharCode.apply(null, bytes.subarray(i, i + passo)));
  return btoa(partes.join(''));
}

// v98 item 8: os endereços com a versão no nome vêm do Blazor (cache de um ano); sem eles, os de sempre.
function preparar(arquivos) {
  if (!preparo) {
    preparo = (async () => {
      if (!window.mapa3dMontar) {
        const r = await fetch(arquivos?.modelo || 'mapa3d/corpo-bp3d.glb');
        if (!r.ok) throw new Error('modelo');
        window.CORPO_BP3D_GLB_BASE64 = base64(await r.arrayBuffer());
        await script(arquivos?.desenho || 'mapa3d/mapa3d.js');
      }
    })().catch((e) => { preparo = null; throw e; });
  }
  return preparo;
}

const parado = () => window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

/** Monta o mapa na caixa. Devolve "pronto", "parado" (reduzir movimento) ou "sem-gl" (sem WebGL ou falha ao carregar). */
export async function iniciar(id, estados, grupos, componente, arquivos) {
  const caixa = document.getElementById(id);
  if (!caixa) return 'sem-gl';
  if (parado()) { caixa.classList.add('mapa3d--parado'); return 'parado'; }
  try {
    await preparar(arquivos);
    const m = window.mapa3dMontar(caixa, {
      estados: Object.assign({}, estados, { __regiao: grupos }),
      aoEscolher: (k) => componente.invokeMethodAsync('EscolherNoMapa', k),
      parado: false,
    });
    if (!(await m.pronto)) { caixa.classList.add('mapa3d--sem-gl'); return 'sem-gl'; }
    mapas.set(id, m);
    caixa.classList.add('mapa3d--pronto');
    const frente = caixa.querySelector('[data-acao=de-frente]');
    if (frente) frente.onclick = () => m.filtro(caixa.dataset.filtro || 'corpo');
    return 'pronto';
  } catch {
    caixa.classList.add('mapa3d--sem-gl');
    return 'sem-gl';
  }
}

export function filtro(id, f) {
  const caixa = document.getElementById(id);
  if (caixa) caixa.dataset.filtro = f;
  mapas.get(id)?.filtro(f);
}

export function selecionar(id, k) { mapas.get(id)?.selecionar(k); }

export function estado(id, k, e) { mapas.get(id)?.mudarEstado?.(k, e); }

export function soltar(id) { mapas.delete(id); }
