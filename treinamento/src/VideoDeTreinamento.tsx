import React, { useEffect, useState } from 'react';
import {
  AbsoluteFill, Img, Sequence, continueRender, delayRender, interpolate, spring, staticFile, useCurrentFrame, useVideoConfig, Easing,
} from 'remotion';
import { ABERTURA, FECHAMENTO, TRANSICAO, linhaDoTempo, quadrosDoPasso } from './tempo.js';

/* Vídeo de treinamento do CDML (dono, 21/11/2026): sem voz, com legenda queimada, no estilo entre o comercial e o educacional.
   Dirigido por dados (manifesto + roteiro). Linguagem do design system v6: fundo claro, fio de 1, lagoa como única cor de ação,
   Plus Jakarta Sans nos títulos e Inter no texto, a Trilha viva como contador de passos. Sem azul-marinho (só dentro do logo),
   sem gradiente, sem emoji, sem música. */

export type Caixa = { x: number; y: number; w: number; h: number };
export type Passo = {
  n: number; imagem: string; depois?: string | null; legenda: string; acao: 'abrir' | 'clicar' | 'digitar' | 'escolher' | 'rolar' | 'tecla' | 'endereco';
  destaque?: Caixa | null; cursor?: { x: number; y: number } | null; texto?: string | null;
};
export type Dados = {
  id: string; titulo: string; resumo: string; categoria: string; proximo: string | null;
  largura: number; altura: number; pasta: string; passos: Passo[];
};

const COR = {
  fundo: '#F2F4F6', superficie: '#FFFFFF', texto: '#1D2022', suave: '#65696F', fio: '#E4E6E9',
  acao: '#017CA7', acaoViva: '#0AA0D2', acaoSuave: '#EAF6FB', acaoTexto: '#00729B',
};
const TITULO = "'Plus Jakarta Sans', Inter, system-ui, sans-serif";
const CORPO = "Inter, system-ui, sans-serif";

// Palco: a janela do sistema e, embaixo, a legenda.
const JANELA = { x: 80, y: 48, w: 1760, h: 840 };
const BARRA = 56; // a barra fina do alto da janela
const VISTA = { w: JANELA.w, h: JANELA.h - BARRA };
const LEGENDA = { x: 80, y: 912, w: 1760, h: 128 };

export function useFontes() {
  const [pega] = useState(() => delayRender('fontes'));
  useEffect(() => {
    const fontes = [
      new FontFace('Plus Jakarta Sans', `url(${staticFile('fontes/plus-jakarta-sans-var.woff2')})`, { weight: '200 800' }),
      new FontFace('Inter', `url(${staticFile('fontes/inter-var.woff2')})`, { weight: '100 900' }),
    ];
    Promise.all(fontes.map((f) => f.load())).then((carregadas) => {
      carregadas.forEach((f) => document.fonts.add(f));
      continueRender(pega);
    }).catch(() => continueRender(pega));
  }, [pega]);
}

type Camera = { z: number; cx: number; cy: number };

function cameraDo(passo: Passo | undefined, d: Dados): Camera {
  const s0 = VISTA.w / d.largura;
  if (!passo?.destaque) return { z: 1, cx: d.largura / 2, cy: d.altura / 2 };
  const b = passo.destaque;
  const z = Math.min(1.55, Math.max(1, Math.min((VISTA.w * 0.5) / (b.w * s0), (VISTA.h * 0.5) / (b.h * s0))));
  return { z, cx: b.x + b.w / 2, cy: b.y + b.h / 2 };
}

/** Escala e deslocamento da captura na vista, com a imagem sempre cobrindo a vista (nunca aparece borda vazia). */
function transformar(c: Camera, d: Dados) {
  const s = (VISTA.w / d.largura) * c.z;
  const tx = Math.min(0, Math.max(VISTA.w - d.largura * s, VISTA.w / 2 - c.cx * s));
  const ty = Math.min(0, Math.max(VISTA.h - d.altura * s, VISTA.h / 2 - c.cy * s));
  return { s, tx, ty };
}

const mistura = (a: Camera, b: Camera, t: number): Camera => ({
  z: a.z + (b.z - a.z) * t, cx: a.cx + (b.cx - a.cx) * t, cy: a.cy + (b.cy - a.cy) * t,
});

const Abertura: React.FC<{ d: Dados }> = ({ d }) => {
  const f = useCurrentFrame();
  const { fps } = useVideoConfig();
  const entra = (atraso: number) => spring({ frame: f - atraso, fps, config: { damping: 200, mass: 0.6 } });
  const sai = interpolate(f, [ABERTURA - 14, ABERTURA], [1, 0], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });
  const linha = interpolate(f, [16, 52], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: Easing.bezier(0.2, 0.8, 0.2, 1) });
  return (
    <AbsoluteFill style={{ background: COR.superficie, opacity: sai }}>
      <div style={{ position: 'absolute', left: 160, top: 96 }}>
        <Img src={staticFile('marca/lagomar-logo-grafite.png')} style={{ width: 297, height: 56, opacity: entra(0) }} />
      </div>
      <div style={{ position: 'absolute', left: 160, top: 0, bottom: 0, width: 1500, display: 'flex', flexDirection: 'column', justifyContent: 'center' }}>
        <div>
        <div style={{ display: 'inline-block', padding: '8px 20px', borderRadius: 999, background: COR.acaoSuave, color: COR.acaoTexto,
          font: `600 28px/36px ${CORPO}`, opacity: entra(4), transform: `translateY(${(1 - entra(4)) * 16}px)` }}>
          {d.categoria} · Treinamento
        </div>
        <h1 style={{ margin: '32px 0 0', font: `700 104px/112px ${TITULO}`, letterSpacing: -2, color: COR.texto,
          opacity: entra(8), transform: `translateY(${(1 - entra(8)) * 24}px)` }}>{d.titulo}</h1>
        <p style={{ margin: '24px 0 0', font: `400 40px/52px ${CORPO}`, color: COR.suave, maxWidth: 1300,
          opacity: entra(14), transform: `translateY(${(1 - entra(14)) * 24}px)` }}>{d.resumo}</p>
        {/* A Trilha viva: os passos do vídeo, que se acendem um a um. */}
        <div style={{ display: 'flex', gap: 12, marginTop: 64 }}>
          {d.passos.map((_, i) => {
            const t = Math.min(1, Math.max(0, linha * d.passos.length - i));
            return <div key={i} style={{ width: 96, height: 8, borderRadius: 8, background: COR.fio, overflow: 'hidden' }}>
              <div style={{ width: `${t * 100}%`, height: '100%', background: COR.acao }} />
            </div>;
          })}
          <span style={{ font: `500 24px/8px ${CORPO}`, color: COR.suave, marginLeft: 12, opacity: linha }}>{d.passos.length} passos</span>
        </div>
        </div>
      </div>
    </AbsoluteFill>
  );
};

const Fechamento: React.FC<{ d: Dados }> = ({ d }) => {
  const f = useCurrentFrame();
  const { fps } = useVideoConfig();
  const disco = spring({ frame: f, fps, config: { damping: 14, mass: 0.7 } });
  const check = interpolate(f, [8, 26], [1, 0], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: Easing.bezier(0.2, 0.8, 0.2, 1) });
  const texto = spring({ frame: f - 10, fps, config: { damping: 200 } });
  const prox = spring({ frame: f - 20, fps, config: { damping: 200 } });
  const entra = interpolate(f, [0, 12], [0, 1], { extrapolateRight: 'clamp' });
  return (
    <AbsoluteFill style={{ background: COR.superficie, opacity: entra, alignItems: 'center', justifyContent: 'center' }}>
      <svg width={176} height={176} viewBox="0 0 176 176" style={{ transform: `scale(${disco})` }}>
        <circle cx={88} cy={88} r={88} fill={COR.acao} />
        <path d="M52 92 L78 116 L126 64" fill="none" stroke="#FFFFFF" strokeWidth={14} strokeLinecap="round" strokeLinejoin="round"
          pathLength={1} strokeDasharray={1} strokeDashoffset={check} />
      </svg>
      <h1 style={{ margin: '48px 0 0', font: `700 104px/112px ${TITULO}`, letterSpacing: -2, color: COR.texto,
        opacity: texto, transform: `translateY(${(1 - texto) * 24}px)` }}>Pronto!</h1>
      <p style={{ margin: '16px 0 0', font: `400 40px/52px ${CORPO}`, color: COR.suave, opacity: texto }}>Agora você já sabe: {d.titulo.toLowerCase()}.</p>
      {d.proximo ? (
        <div style={{ marginTop: 56, display: 'flex', alignItems: 'center', gap: 16, padding: '16px 32px', borderRadius: 16,
          border: `1px solid ${COR.fio}`, opacity: prox, transform: `translateY(${(1 - prox) * 16}px)` }}>
          <span style={{ font: `500 28px/36px ${CORPO}`, color: COR.suave }}>Próximo vídeo</span>
          <span style={{ font: `700 32px/40px ${TITULO}`, color: COR.acaoTexto }}>{d.proximo} →</span>
        </div>
      ) : null}
      <Img src={staticFile('marca/lagomar-logo-grafite.png')} style={{ position: 'absolute', bottom: 64, width: 212, height: 40, opacity: 0.9 }} />
    </AbsoluteFill>
  );
};

const Cursor: React.FC<{ x: number; y: number; aperta: number }> = ({ x, y, aperta }) => (
  <svg width={40} height={40} viewBox="0 0 24 24" style={{ position: 'absolute', left: x - 6, top: y - 3, transform: `scale(${1 - aperta * 0.15})`,
    transformOrigin: '6px 3px', filter: 'drop-shadow(0 2px 4px rgba(0,0,0,.25))' }}>
    <path d="M5 3 L19 12 L12.5 13.5 L16 20.5 L13.2 21.8 L9.8 14.8 L5 19 Z" fill={COR.texto} stroke="#FFFFFF" strokeWidth={1.4} strokeLinejoin="round" />
  </svg>
);

const Palco: React.FC<{ d: Dados }> = ({ d }) => {
  const frame = useCurrentFrame() + ABERTURA; // o palco começa depois da abertura
  const { fps } = useVideoConfig();
  const { inicios } = linhaDoTempo(d.passos);
  let i = 0;
  for (let k = 0; k < inicios.length; k++) if (frame >= inicios[k]) i = k;
  const passo = d.passos[i];
  const f = frame - inicios[i];
  const dur = quadrosDoPasso(passo);

  // Câmera: viaja do passo anterior (ou da visão geral) até o destaque, com mola sem repique.
  const anterior = i === 0 ? { z: 1, cx: d.largura / 2, cy: d.altura / 2 } : cameraDo(d.passos[i - 1], d);
  const alvo = cameraDo(passo, d);
  const viagem = spring({ frame: f, fps, config: { damping: 200, mass: 0.9 }, durationInFrames: TRANSICAO + 10 });
  const cam = mistura(anterior, alvo, viagem);
  const { s, tx, ty } = transformar(cam, d);

  // A tela "depois": entra depois do clique, por cima da "antes". Troca curta (8 quadros): as duas telas quase nunca
  // aparecem juntas, então não fica fantasma quando a tela nova rolou ou mudou de lugar.
  const inicioDepois = passo.acao === 'digitar' ? dur : 64;
  const depois = passo.depois ? interpolate(f, [inicioDepois, inicioDepois + 8], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: Easing.out(Easing.cubic) }) : 0;

  // Destaque: anel lagoa e o resto levemente apagado; some quando a tela muda.
  const anel = spring({ frame: f - 12, fps, config: { damping: 18, mass: 0.6 } });
  const apagar = interpolate(f, [12, 28], [0, 1], { extrapolateRight: 'clamp' }) * (1 - depois);
  const b = passo.destaque;
  const caixa = b ? { x: tx + b.x * s, y: ty + b.y * s, w: b.w * s, h: b.h * s } : null;

  // Cursor: do alvo anterior até o atual; clica com pulso.
  const deCursor = i === 0 ? { x: VISTA.w * 0.62, y: VISTA.h * 0.7 } : (() => {
    const p = d.passos[i - 1]; const ca = transformar(cameraDo(p, d), d);
    return p.cursor ? { x: ca.tx + p.cursor.x * ca.s, y: ca.ty + p.cursor.y * ca.s } : { x: VISTA.w / 2, y: VISTA.h / 2 };
  })();
  const paraCursor = passo.cursor ? { x: tx + passo.cursor.x * s, y: ty + passo.cursor.y * s } : null;
  const anda = interpolate(f, [14, 44], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: Easing.bezier(0.3, 0, 0.2, 1) });
  const cursor = paraCursor ? { x: deCursor.x + (paraCursor.x - deCursor.x) * anda, y: deCursor.y + (paraCursor.y - deCursor.y) * anda } : null;
  const clica = passo.acao === 'clicar' || passo.acao === 'digitar' || passo.acao === 'escolher';
  const aperta = clica ? interpolate(f, [48, 52, 58], [0, 1, 0], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' }) : 0;
  const pulso = clica ? interpolate(f, [50, 72], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp', easing: Easing.out(Easing.quad) }) : 0;

  // Texto digitado letra a letra, dentro do campo.
  // Onde o texto começa no campo, em pixels da captura: campo comum 16 + fio de 1 (componentes.css); busca com ícone
  // (o campo de 32 do menu) começa em 40; na busca Ctrl K o ícone fica fora da caixa. Caixa alta (textarea): texto no alto.
  const recuo = b ? (b.h <= 32 ? 40 : 17) : 17;
  const alto = b ? b.h > 56 : false;
  const letras = passo.acao === 'digitar' && passo.texto ? Math.max(0, Math.min(passo.texto.length, Math.floor((f - 60) / 4))) : 0;

  // Legenda: entra subindo a cada passo.
  const leg = spring({ frame: f, fps, config: { damping: 200, mass: 0.6 } });

  return (
    <AbsoluteFill style={{ background: COR.fundo }}>
      <div style={{ position: 'absolute', left: JANELA.x, top: JANELA.y, width: JANELA.w, height: JANELA.h, borderRadius: 24, overflow: 'hidden',
        background: COR.superficie, border: `1px solid ${COR.fio}`, boxShadow: '0 24px 64px rgba(29,32,34,0.10)' }}>
        <div style={{ height: BARRA, display: 'flex', alignItems: 'center', gap: 16, padding: '0 24px', borderBottom: `1px solid ${COR.fio}`, background: COR.superficie }}>
          <span style={{ width: 12, height: 12, borderRadius: 12, background: COR.acao }} />
          <span style={{ font: `600 24px/32px ${CORPO}`, color: COR.texto }}>Centro Médico Lagomar</span>
          <span style={{ font: `400 24px/32px ${CORPO}`, color: COR.suave }}>· {d.categoria}</span>
          {/* Passo "endereco": a pessoa abre a tela pelo endereço; o caminho é digitado na barra, letra a letra. */}
          {passo.acao === 'endereco' && passo.texto ? (
            <span style={{ marginLeft: 'auto', display: 'inline-flex', alignItems: 'center', height: 40, minWidth: 480, padding: '0 16px', borderRadius: 999,
              border: `2px solid ${COR.acao}`, background: COR.acaoSuave, font: `500 22px/32px ${CORPO}`, color: COR.texto, opacity: Math.min(1, Math.max(0, (f - 8) / 12)) }}>
              {passo.texto.slice(0, Math.max(0, Math.min(passo.texto.length, Math.floor((f - 24) / 4))))}
              <span style={{ width: 2, height: 22, background: COR.acao, marginLeft: 2 }} />
            </span>
          ) : null}
        </div>
        <div style={{ position: 'relative', width: VISTA.w, height: VISTA.h, overflow: 'hidden' }}>
          <Img src={staticFile(`${d.pasta}/${passo.imagem}`)} style={{ position: 'absolute', left: tx, top: ty, width: d.largura * s, height: d.altura * s }} />
          {passo.depois ? <Img src={staticFile(`${d.pasta}/${passo.depois}`)} style={{ position: 'absolute', left: tx, top: ty, width: d.largura * s, height: d.altura * s, opacity: depois }} /> : null}
          {caixa ? (
            <div style={{ position: 'absolute', left: caixa.x - 6, top: caixa.y - 6, width: caixa.w + 12, height: caixa.h + 12, borderRadius: 14,
              border: `3px solid ${COR.acao}`, opacity: Math.min(1, anel) * (1 - depois), transform: `scale(${0.94 + 0.06 * anel})`,
              boxShadow: `0 0 0 6px rgba(10,160,210,${0.22 * anel}), 0 0 0 4000px rgba(18,20,22,${0.32 * apagar})` }} />
          ) : null}
          {caixa && letras > 0 ? (
            <div style={{ position: 'absolute', left: caixa.x + 3 * s, paddingLeft: (recuo - 3) * s, top: caixa.y + 3 * s, height: caixa.h - 6 * s,
              right: VISTA.w - caixa.x - caixa.w + 16 * s, display: 'flex', alignItems: alto ? 'flex-start' : 'center', paddingTop: alto ? 9 * s : 0,
              background: COR.superficie, font: `400 ${Math.round(16 * s)}px/${Math.round(24 * s)}px ${CORPO}`, color: COR.texto, borderRadius: 13 * s }}>
              {passo.texto!.slice(0, letras)}<span style={{ width: 2 * s, height: 22 * s, background: COR.acao, marginLeft: 2 * s, alignSelf: alto ? 'flex-start' : 'center', marginTop: alto ? 1 * s : 0 }} />
            </div>
          ) : null}
          {cursor && pulso > 0 && pulso < 1 ? (
            <div style={{ position: 'absolute', left: cursor.x - 40 * pulso, top: cursor.y - 40 * pulso, width: 80 * pulso, height: 80 * pulso, borderRadius: 999,
              border: `3px solid ${COR.acaoViva}`, opacity: 1 - pulso }} />
          ) : null}
          {cursor ? <Cursor x={cursor.x} y={cursor.y} aperta={aperta} /> : null}
        </div>
      </div>
      <div style={{ position: 'absolute', left: LEGENDA.x, top: LEGENDA.y, width: LEGENDA.w, height: LEGENDA.h, display: 'flex', alignItems: 'center', gap: 32 }}>
        <div style={{ display: 'flex', flexDirection: 'column', gap: 12, minWidth: 200 }}>
          <span style={{ font: `600 22px/28px ${CORPO}`, color: COR.acaoTexto }}>Passo {i + 1} de {d.passos.length}</span>
          <div style={{ display: 'flex', gap: 6 }}>
            {d.passos.map((_, k) => {
              const cheio = k < i ? 1 : k > i ? 0 : interpolate(f, [0, dur], [0, 1], { extrapolateRight: 'clamp' });
              return <div key={k} style={{ width: 28, height: 6, borderRadius: 6, background: COR.fio, overflow: 'hidden' }}>
                <div style={{ width: `${cheio * 100}%`, height: '100%', background: COR.acao }} />
              </div>;
            })}
          </div>
        </div>
        <p style={{ margin: 0, flex: 1, font: `600 44px/56px ${TITULO}`, letterSpacing: -0.5, color: COR.texto,
          opacity: leg, transform: `translateY(${(1 - leg) * 16}px)` }}>{passo.legenda}</p>
      </div>
    </AbsoluteFill>
  );
};

export const VideoDeTreinamento: React.FC<{ dados: Dados }> = ({ dados }) => {
  useFontes();
  const { total } = linhaDoTempo(dados.passos);
  const entra = interpolate(useCurrentFrame(), [ABERTURA - 14, ABERTURA], [0, 1], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });
  return (
    <AbsoluteFill style={{ background: COR.fundo }}>
      <Sequence from={ABERTURA - 14} durationInFrames={total - FECHAMENTO - ABERTURA + 14 + 12}>
        <AbsoluteFill style={{ opacity: entra }}>
          <Sequence from={14}><Palco d={dados} /></Sequence>
        </AbsoluteFill>
      </Sequence>
      <Sequence durationInFrames={ABERTURA}><Abertura d={dados} /></Sequence>
      <Sequence from={total - FECHAMENTO}><Fechamento d={dados} /></Sequence>
    </AbsoluteFill>
  );
};
