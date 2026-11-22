import React from 'react';
import { AbsoluteFill, Img, staticFile } from 'remotion';
import { useFontes, type Caixa } from './VideoDeTreinamento';

/* Capa do vídeo (pôster do cartão da aba Treinamento), 1280×720. Pedido do Chefe/dono (21/11/2026): capa própria, legível de
   longe e diferente entre os 32 — no padrão das capas de curso de produto. À esquerda, a marca, o selo (categoria · perfil), o
   título grande e os passos; à direita, um painel na cor viva da categoria com um recorte NÍTIDO da tela daquele vídeo (o
   destaque principal, sem escurecer). Sem gradiente, sem azul-marinho fora do logo, sem emoji. */

export type DadosDaCapa = {
  titulo: string; categoria: string; perfil: string; passos: number; duracao: string;
  pasta: string; imagem: string; largura: number; altura: number; destaque: Caixa | null;
  /** false quando a imagem é a tela "depois": o destaque foi medido na "antes" e pode ter mudado de lugar. */
  anel: boolean;
};

/** Uma cor viva por categoria (as 6 categorias de tarefa da aba). Só aqui, no pôster; nenhuma é azul-marinho. */
export const CORES_DAS_CATEGORIAS: Record<string, { cor: string; suave: string; texto: string }> = {
  'Primeiros passos': { cor: '#017CA7', suave: '#EAF6FB', texto: '#00729B' },
  'Agenda e recepção': { cor: '#F2B705', suave: '#FFF3D5', texto: '#855904' },
  'Atendimento': { cor: '#E4572E', suave: '#FEEBE5', texto: '#B2391A' },
  'Financeiro': { cor: '#00884D', suave: '#D8FCD8', texto: '#02782E' },
  'Gestão': { cor: '#6FBFDC', suave: '#DDF5FF', texto: '#00729B' },
  'Configuração': { cor: '#44484C', suave: '#EEF0F3', texto: '#44484C' },
  // Fora da aba da equipe: o vídeo do portal, para o paciente.
  'Portal do paciente': { cor: '#0AA0D2', suave: '#DDF5FF', texto: '#00729B' },
};

const TITULO = "'Plus Jakarta Sans', Inter, system-ui, sans-serif";
const CORPO = "Inter, system-ui, sans-serif";
const PAINEL = { x: 616, y: 32, w: 632, h: 656 };
const CARTAO = { x: 56, y: 72, w: 680, h: 600 }; // sai pela direita e por baixo do painel, de propósito

/** Recorte da captura em volta do destaque: largo o bastante para ter contexto, estreito o bastante para ler o texto. */
function recorte(d: DadosDaCapa) {
  const prop = CARTAO.w / CARTAO.h;
  const b = d.destaque ?? { x: d.largura * 0.3, y: d.altura * 0.25, w: d.largura * 0.4, h: d.altura * 0.3 };
  let cw = Math.min(1040, Math.max(560, b.w * 1.7, b.h * 1.7 * prop));
  let ch = cw / prop;
  if (ch > d.altura) { ch = d.altura; cw = ch * prop; }
  // O destaque fica no terço de cima à esquerda do cartão (o resto do cartão é cortado pelo painel).
  const x0 = Math.max(0, Math.min(d.largura - cw, b.x + b.w / 2 - cw * 0.4));
  const y0 = Math.max(0, Math.min(d.altura - ch, b.y + b.h / 2 - ch * 0.38));
  return { x0, y0, s: CARTAO.w / cw, b };
}

export const Capa: React.FC<{ capa: DadosDaCapa }> = ({ capa: d }) => {
  useFontes();
  const c = CORES_DAS_CATEGORIAS[d.categoria] ?? CORES_DAS_CATEGORIAS['Primeiros passos'];
  const { x0, y0, s, b } = recorte(d);
  const longo = d.titulo.length > 34;
  return (
    <AbsoluteFill style={{ background: '#FFFFFF' }}>
      <div style={{ position: 'absolute', left: 64, top: 56, right: 1280 - PAINEL.x + 48, bottom: 56, display: 'flex', flexDirection: 'column' }}>
        <Img src={staticFile('marca/lagomar-logo-grafite.png')} style={{ width: 170, height: 32 }} />
        <div style={{ flex: 1 }} />
        <div style={{ display: 'flex' }}>
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 12, height: 40, padding: '0 20px 0 16px', borderRadius: 999,
            background: c.suave, color: c.texto, font: `600 20px/24px ${CORPO}` }}>
            <span style={{ width: 12, height: 12, borderRadius: 12, background: c.cor }} />
            {d.categoria}{d.perfil && d.perfil !== d.categoria ? <span style={{ color: '#65696F', fontWeight: 500 }}>· {d.perfil}</span> : null}
          </span>
        </div>
        <h1 style={{ margin: '24px 0 0', font: `700 ${longo ? 52 : 60}px/${longo ? 60 : 68}px ${TITULO}`, letterSpacing: '-0.02em', color: '#1D2022' }}>{d.titulo}</h1>
        <p style={{ margin: '24px 0 0', font: `500 22px/28px ${CORPO}`, color: '#65696F', fontVariantNumeric: 'tabular-nums' }}>
          {d.passos} passos · {d.duracao}
        </p>
      </div>
      <div style={{ position: 'absolute', left: PAINEL.x, top: PAINEL.y, width: PAINEL.w, height: PAINEL.h, borderRadius: 24, overflow: 'hidden', background: c.cor }}>
        <div style={{ position: 'absolute', left: CARTAO.x, top: CARTAO.y, width: CARTAO.w, height: CARTAO.h, borderRadius: 16, overflow: 'hidden',
          background: '#FFFFFF', boxShadow: '0 24px 48px rgba(18,20,22,0.22), 0 0 0 1px rgba(18,20,22,0.08)' }}>
          <Img src={staticFile(`${d.pasta}/${d.imagem}`)} style={{ position: 'absolute', left: -x0 * s, top: -y0 * s, width: d.largura * s, height: d.altura * s }} />
          {d.destaque && d.anel ? (
            <div style={{ position: 'absolute', left: (b.x - x0) * s - 6, top: (b.y - y0) * s - 6, width: b.w * s + 12, height: b.h * s + 12,
              borderRadius: 14, border: `3px solid ${c.cor === '#6FBFDC' || c.cor === '#F2B705' ? '#1D2022' : c.cor}` }} />
          ) : null}
        </div>
      </div>
    </AbsoluteFill>
  );
};
