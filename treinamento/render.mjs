// Renderiza um vídeo de treinamento (ou todos os do lote): node render.mjs <id> [<id> ...]
// Lê capturas/<id>/manifesto.json e roteiros/*/<id>.json da raiz compartilhada (TREINAMENTO_RAIZ), gera renders/<id>.mp4
// (1920x1080, 30 fps, H.264 CRF 20, sem áudio), renders/<id>.jpg (pôster), renders/<id>.vtt (legendas) e atualiza
// renders/catalogo.json. Um vídeo por vez, concurrency 1 (máquina de 2 núcleos).
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { bundle } from '@remotion/bundler';
import { renderMedia, renderStill, selectComposition } from '@remotion/renderer';
import { ABERTURA, FPS, linhaDoTempo } from './src/tempo.js';

const aqui = path.dirname(fileURLToPath(import.meta.url));
const RAIZ = process.env.TREINAMENTO_RAIZ ?? '/var/lib/openbot/OpenBot/Shared/CDML/treinamento';
const SAIDA = process.env.TREINAMENTO_SAIDA ?? path.join(RAIZ, 'renders');
const NAVEGADOR = process.env.TREINAMENTO_NAVEGADOR || undefined; // opcional: um Chrome headless já instalado
const publico = path.join(aqui, 'public');
const wwwroot = path.join(aqui, '..', 'src', 'CDML.Web', 'wwwroot');

function copiar(de, para) { fs.mkdirSync(path.dirname(para), { recursive: true }); fs.copyFileSync(de, para); }
function roteiroDe(id) {
  const base = path.join(RAIZ, 'roteiros');
  for (const perfil of fs.existsSync(base) ? fs.readdirSync(base) : []) {
    const f = path.join(base, perfil, `${id}.json`);
    if (fs.existsSync(f)) return { ...JSON.parse(fs.readFileSync(f, 'utf8')), _perfil: perfil };
  }
  return {};
}
// Sem "proximo" no roteiro: o vídeo seguinte do mesmo perfil, pela ordem (o piloto fica de fora).
function proximoDe(roteiro) {
  if (roteiro.proximo) return roteiro.proximo;
  if (!roteiro._perfil) return null;
  const pasta = path.join(RAIZ, 'roteiros', roteiro._perfil);
  const irmaos = fs.readdirSync(pasta).filter((a) => a.endsWith('.json') && !a.startsWith('piloto'))
    .map((a) => JSON.parse(fs.readFileSync(path.join(pasta, a), 'utf8')))
    .filter((r) => (r.ordem ?? 0) > (roteiro.ordem ?? 0)).sort((a, b) => a.ordem - b.ordem);
  return irmaos[0]?.titulo ?? null;
}
const tempoVtt = (q) => { const s = q / FPS; const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), r = (s % 60).toFixed(3).padStart(6, '0');
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${r}`; };

// --so-capas: refaz só a capa (pôster), a legenda .vtt e o item do catálogo, sem renderizar o vídeo de novo.
const SO_CAPAS = process.argv.includes('--so-capas');
const ids = process.argv.slice(2).filter((a) => !a.startsWith('--'));
if (ids.length === 0) { console.error('Uso: node render.mjs [--so-capas] <id> [<id> ...]'); process.exit(2); }

// Perfil da pasta do roteiro → nome no selo da capa. Ordem do dia: recepção → enfermagem → consultório → financeiro → gestão → master.
const PERFIS = { recepcao: 'Recepção', enfermagem: 'Enfermagem', medico: 'Profissional', financeiro: 'Financeiro', gerente: 'Gerência', master: 'Master',
  // Pastas de assunto (não de perfil): o selo da capa usa o primeiro perfil do roteiro.
  // A ordem das chaves é a ordem no catálogo: as já publicadas (até configuracao = 7) não mudam de lugar.
  configuracao: null, cadastros: null, equipe: null, faturamento: null, paciente: null };
// Pasta de assunto: o primeiro perfil do roteiro; vídeo para quase todos os perfis (o chat da equipe): "Toda a equipe".
const seloDoPerfil = (roteiro) => PERFIS[roteiro._perfil] ?? ((roteiro.perfis?.length ?? 0) >= 5 ? 'Toda a equipe' : roteiro.perfis?.[0] ?? '');
const ORDEM_DO_DIA = Object.keys(PERFIS);
// As visões gerais (ordem 0) vêm antes de tudo; depois cada perfil na ordem do dia, cada vídeo na ordem do roteiro.
const ordemNoCatalogo = (roteiro) => { const k = (ORDEM_DO_DIA.indexOf(roteiro._perfil) + 1) || ORDEM_DO_DIA.length + 1; return (roteiro.ordem ?? 0) === 0 ? k : k * 100 + roteiro.ordem; };
const duracaoLegivel = (seg) => (seg < 60 ? `${seg} s` : `${Math.floor(seg / 60)} min${seg % 60 ? ` ${seg % 60} s` : ''}`);

/** O passo da capa: um destaque fora do menu, de tamanho médio, de preferência onde a pessoa age. Na digitação, a tela já
 *  preenchida (o "depois"). */
function passoDaCapa(m, escolhido) {
  // O roteiro pode escolher o passo da capa ("capa": n) quando a escolha automática repete o recorte de outro vídeo.
  const fixo = escolhido ? m.passos.find((p) => p.n === escolhido && p.destaque) : null;
  if (fixo) {
    const imagem = fixo.acao === 'digitar' && fixo.depois ? fixo.depois : fixo.imagem;
    return { imagem, destaque: fixo.destaque, anel: imagem === fixo.imagem };
  }
  const area = m.largura * m.altura;
  let melhor = null, nota = -Infinity;
  m.passos.forEach((p, k) => {
    const b = p.destaque;
    if (!b || b.x < 380) return; // o menu lateral é igual em todos os vídeos
    // A busca Ctrl K (digitar e fechar com Esc logo depois) acinzenta a tela toda: não serve de capa.
    if (p.acao === 'digitar' && m.passos[k + 1]?.acao === 'tecla') return;
    const fracao = (b.w * b.h) / area;
    if (fracao < 0.002 || fracao > 0.35) return;
    const n = -Math.abs(Math.log(fracao / 0.05)) + (p.acao === 'clicar' || p.acao === 'escolher' ? 0.6 : p.acao === 'digitar' ? 0.3 : 0) + (p.n > 1 ? 0.2 : 0);
    if (n > nota) { nota = n; melhor = p; }
  });
  if (melhor) {
    const imagem = melhor.acao === 'digitar' && melhor.depois ? melhor.depois : melhor.imagem;
    return { imagem, destaque: melhor.destaque, anel: imagem === melhor.imagem };
  }
  // Vídeo só de menu (as visões gerais): a tela que o primeiro clique no menu abre, no alto da área de trabalho, sem anel.
  const clique = m.passos.find((p) => p.acao === 'clicar' && p.depois) ?? m.passos[0];
  const trabalho = { x: Math.round(m.largura * 0.22), y: Math.round(m.altura * 0.04), w: Math.round(m.largura * 0.36), h: Math.round(m.altura * 0.3) };
  return { imagem: clique.depois ?? clique.imagem, destaque: trabalho, anel: false };
}

// Marca e fontes do próprio sistema (nada de fora).
copiar(path.join(wwwroot, 'fontes', 'inter-var.woff2'), path.join(publico, 'fontes', 'inter-var.woff2'));
copiar(path.join(wwwroot, 'fontes', 'plus-jakarta-sans-var.woff2'), path.join(publico, 'fontes', 'plus-jakarta-sans-var.woff2'));
copiar(path.join(wwwroot, 'marca', 'lagomar-logo-grafite.png'), path.join(publico, 'marca', 'lagomar-logo-grafite.png'));

// As capturas entram em public/ ANTES do bundle: o bundle copia public/ uma vez só (copiar depois dá 404 no render).
for (const id of ids) {
  const pastaCap = path.join(RAIZ, 'capturas', id);
  const m = JSON.parse(fs.readFileSync(path.join(pastaCap, 'manifesto.json'), 'utf8'));
  for (const p of m.passos) for (const img of [p.imagem, p.depois].filter(Boolean)) copiar(path.join(pastaCap, img), path.join(publico, 'capturas', id, img));
}
fs.mkdirSync(SAIDA, { recursive: true });
const pacote = await bundle({ entryPoint: path.join(aqui, 'src', 'index.ts'), publicDir: publico });
// Os vídeos do portal do paciente ficam na aba da EQUIPE, para a recepção mandar ao paciente (dono, 22/11/2026). Roteiro só
// com o perfil "Paciente" entra no catalogo.json com os perfis da recepção, em "Agenda e recepção"; nunca há catálogo à parte.
const ehDoPaciente = (roteiro) => (roteiro.perfis ?? []).length > 0 && roteiro.perfis.every((p) => p === 'Paciente');
const FRASE_DO_PACIENTE = 'Para a recepção mandar ao paciente.';
const paraAEquipe = (roteiro) => !ehDoPaciente(roteiro) ? roteiro : { ...roteiro, perfis: ['Recepção', 'Gerente', 'Master'], categoria: 'Agenda e recepção',
  tema: roteiro.tema ?? 'Portal do paciente',
  resumo: (roteiro.resumo ?? '').includes(FRASE_DO_PACIENTE) ? roteiro.resumo : `${(roteiro.resumo ?? '').trim()} ${FRASE_DO_PACIENTE}`.trim() };
const lerCatalogo = (arq) => (fs.existsSync(arq) ? JSON.parse(fs.readFileSync(arq, 'utf8')) : []);

for (const id of ids) {
  const pastaCap = path.join(RAIZ, 'capturas', id);
  const manifesto = JSON.parse(fs.readFileSync(path.join(pastaCap, 'manifesto.json'), 'utf8'));
  const roteiro = paraAEquipe(roteiroDe(id));
  // No vídeo (abertura e barra da janela) vai o tema da tela ("Contas a pagar"); no catálogo e na capa, a categoria de tarefa.
  const dados = {
    id, titulo: roteiro.titulo ?? id, resumo: roteiro.resumo ?? '', categoria: roteiro.tema ?? roteiro.categoria ?? 'Treinamento', proximo: proximoDe(roteiro),
    largura: manifesto.largura, altura: manifesto.altura, pasta: `capturas/${id}`, passos: manifesto.passos,
  };
  const inputProps = { dados };
  const composicao = await selectComposition({ serveUrl: pacote, id: 'Treinamento', inputProps, browserExecutable: NAVEGADOR });
  const mp4 = path.join(SAIDA, `${id}.mp4`);
  console.log(`[${id}] ${composicao.durationInFrames} quadros (${(composicao.durationInFrames / FPS).toFixed(1)} s)`);
  if (!SO_CAPAS) await renderMedia({ composition: composicao, serveUrl: pacote, codec: 'h264', crf: 20, muted: true, concurrency: 1, outputLocation: mp4,
    inputProps, browserExecutable: NAVEGADOR, pixelFormat: 'yuv420p',
    onProgress: ({ progress }) => { if (Math.round(progress * 100) % 10 === 0) process.stdout.write(`\r[${id}] ${Math.round(progress * 100)}%   `); } });
  console.log('');
  const { inicios, total } = linhaDoTempo(manifesto.passos);
  // Pôster: a capa própria (1280×720), não um quadro do vídeo.
  const categoria = roteiro.categoria ?? 'Primeiros passos';
  const capa = { titulo: dados.titulo, categoria, perfil: seloDoPerfil(roteiro), passos: manifesto.passos.length,
    duracao: duracaoLegivel(Math.round(total / FPS)), pasta: dados.pasta, largura: manifesto.largura, altura: manifesto.altura, ...passoDaCapa(manifesto, roteiro.capa) };
  const still = await selectComposition({ serveUrl: pacote, id: 'Capa', inputProps: { capa }, browserExecutable: NAVEGADOR });
  await renderStill({ composition: still, serveUrl: pacote, output: path.join(SAIDA, `${id}.jpg`), imageFormat: 'jpeg', jpegQuality: 82,
    inputProps: { capa }, browserExecutable: NAVEGADOR });
  // Legendas: o título na abertura, cada passo no seu tempo, o "Pronto!" no fim.
  const linhas = ['WEBVTT', '', `1\n${tempoVtt(0)} --> ${tempoVtt(ABERTURA)}\n${dados.titulo}`];
  manifesto.passos.forEach((p, k) => linhas.push('', `${k + 2}\n${tempoVtt(inicios[k])} --> ${tempoVtt(k + 1 < inicios.length ? inicios[k + 1] : total - 72)}\n${p.legenda}`));
  linhas.push('', `${manifesto.passos.length + 2}\n${tempoVtt(total - 72)} --> ${tempoVtt(total)}\nPronto!${dados.proximo ? ` Próximo vídeo: ${dados.proximo}.` : ''}`);
  fs.writeFileSync(path.join(SAIDA, `${id}.vtt`), linhas.join('\n') + '\n');
  const item = { id, titulo: dados.titulo, resumo: dados.resumo, perfis: roteiro.perfis ?? [], categoria, ordem: ordemNoCatalogo(roteiro),
    duracaoEmSegundos: Math.round(total / FPS), video: `${id}.mp4`, poster: `${id}.jpg`, legendas: `${id}.vtt` };
  if (id.startsWith('piloto')) { console.log(`[${id}] piloto: fora do catálogo`); continue; }
  const catalogoArq = path.join(SAIDA, 'catalogo.json');
  const catalogo = lerCatalogo(catalogoArq);
  const i = catalogo.findIndex((c) => c.id === id);
  if (i >= 0) catalogo[i] = item; else catalogo.push(item);
  catalogo.sort((a, b) => a.ordem - b.ordem); // ordem do dia: visão geral de cada perfil primeiro, depois as tarefas
  fs.writeFileSync(catalogoArq, JSON.stringify(catalogo, null, 2) + '\n');
  console.log(`[${id}] pronto: ${mp4}`);
}
