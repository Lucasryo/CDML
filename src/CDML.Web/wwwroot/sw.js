// O service worker do CDML (dono, 19/11/2026: "o portal precisa parecer e se comportar como um aplicativo").
// Faz SÓ duas coisas:
//  1. sem internet, a navegação mostra /offline.html ("Sem internet: o sistema precisa de conexão");
//  2. guarda os arquivos estáticos da aparência (css, fontes, marca) para abrir mais rápido.
// JavaScript NUNCA vem do cache do service worker (19/11/2026: um cdml.js ausente derrubou o circuito 17 vezes): vai sempre à
// rede, e o navegador revalida pelo ETag. O estático nunca responde vazio: sem cópia e sem rede, é erro de rede explícito.
// A VERSAO é trocada pelo commit em tools/empacotar.sh: cada publicação limpa o cache antigo.
// NUNCA guarda página nem dado: nada de /_blazor (a conexão das telas), /_framework, /portal, /entrar, /api nem qualquer página
// com sessão. Dado de paciente não vai para o aparelho (LGPD). Só é registrado em HTTPS (cdml-pwa.js).
'use strict';
const VERSAO = 'cdml-estatico-v2';
const OFFLINE = '/offline.html';
const PRE = [OFFLINE, '/marca/lagomar-icone.svg', '/marca/app-192.png'];
// Só estes prefixos entram no cache: arquivos públicos, iguais para todo mundo.
// CSS também vem sempre da rede (20/11/2026, dossiê D006): o cache "primeiro do aparelho" com nome fixo fez celulares
// continuarem com o CSS antigo depois de cada publicação (a lista em cartão não aparecia). O Nginx manda no-cache: o
// navegador revalida pelo ETag (304, barato). Só fontes e marca, que não mudam, ficam guardadas.
const ESTATICOS = ['/fontes/', '/marca/'];
// Nunca interceptados (a regra é explícita, além de não estarem em ESTATICOS).
const NUNCA = ['/_blazor', '/_framework', '/portal', '/entrar', '/api', '/sair', '/minha-conta'];

self.addEventListener('install', (e) => {
  e.waitUntil(caches.open(VERSAO).then((c) => c.addAll(PRE)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (e) => {
  e.waitUntil(caches.keys().then((ks) => Promise.all(ks.filter((k) => k !== VERSAO).map((k) => caches.delete(k)))).then(() => self.clients.claim()));
});

function nunca(caminho) { return NUNCA.some((p) => caminho === p || caminho.startsWith(p + '/') || caminho.startsWith(p + '?')); }
function estatico(caminho) { return ESTATICOS.some((p) => caminho.startsWith(p)); }

self.addEventListener('fetch', (e) => {
  const req = e.request;
  if (req.method !== 'GET') return;
  const url = new URL(req.url);
  if (url.origin !== self.location.origin) return;

  // Navegação: sempre da rede (nada de página guardada); sem rede, a página de "sem internet".
  if (req.mode === 'navigate') {
    e.respondWith(fetch(req).catch(() => caches.match(OFFLINE)));
    return;
  }

  if (nunca(url.pathname) || !estatico(url.pathname)) return;

  // Estático: responde do cache e atualiza por trás (o CSS novo chega na próxima abertura). Nunca responde undefined.
  e.respondWith(caches.open(VERSAO).then(async (c) => {
    const guardado = await c.match(req);
    const daRede = fetch(req).then((r) => { if (r.ok && r.type === 'basic') c.put(req, r.clone()); return r; })
      .catch(() => guardado || Response.error());
    return guardado || daRede;
  }));
});
