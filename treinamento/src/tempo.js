// Os tempos do vídeo, num lugar só: a composição (Remotion) e o render.mjs (legendas .vtt e duração do catálogo) usam estes.
export const FPS = 30;
export const ABERTURA = 72; // 2,4 s
export const FECHAMENTO = 72;
export const TRANSICAO = 18; // a câmera viaja entre passos

/** Quadros de um passo: tempo de leitura da legenda (mín. 4,5 s; 4 s no passo sem ação) + o texto digitado + a troca para a tela "depois". */
export function quadrosDoPasso(passo) {
  const base = Math.max(135, 45 + Math.round((passo.legenda || '').length * 2.2));
  // Passo sem ação (só mostrar): 10% mais curto (QA do piloto, aprovado pelo dono em 21/11/2026).
  const leitura = passo.acao === 'abrir' ? Math.round(base * 0.9) : base;
  const digitar = (passo.acao === 'digitar' || passo.acao === 'endereco') && passo.texto ? passo.texto.length * 4 + 24 : 0;
  const depois = passo.depois ? 36 : 0;
  return leitura + digitar + depois;
}

/** O início de cada passo (em quadros), a partir do fim da abertura, e a duração total. */
export function linhaDoTempo(passos) {
  let t = ABERTURA;
  const inicios = passos.map((p) => { const i = t; t += quadrosDoPasso(p); return i; });
  return { inicios, total: t + FECHAMENTO };
}
