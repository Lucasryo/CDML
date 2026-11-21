# Vídeos de treinamento (Remotion)

Pedido do dono (21/11/2026): vídeos que ensinam o CDML passo a passo, sem voz, com legendas, no estilo entre o comercial e o
educacional. Contrato entre as frentes: `Shared/CDML/treinamento/CONTRATO.md`.

- Dirigido por dados: `capturas/<id>/manifesto.json` (Qualidade CDML) + `roteiros/<perfil>/<id>.json` (UX CDML), na raiz
  compartilhada (`TREINAMENTO_RAIZ`, padrão `/var/lib/openbot/OpenBot/Shared/CDML/treinamento`).
- `src/VideoDeTreinamento.tsx`: abertura (marca, título, resumo, a Trilha viva dos passos) → passos (zoom e pan com mola até o
  destaque, anel lagoa e o resto apagado, cursor até o alvo com pulso no clique, texto digitado letra a letra, troca "antes" →
  "depois", legenda queimada com o contador de passos) → fechamento ("Pronto!" e o próximo vídeo).
- `src/tempo.js`: os tempos, num lugar só (a composição e as legendas .vtt usam os mesmos).
- Design system v6: Plus Jakarta Sans e Inter do próprio sistema, lagoa `#017CA7`, fio de 1, sem azul-marinho fora do logo,
  sem gradiente, sem emoji, sem música (sem áudio).

```bash
export PATH=/var/lib/openbot/OpenBot/Shared/ferramentas/node/bin:$PATH
npm ci
npm run tipos                         # TypeScript
node render.mjs <id> [<id> ...]       # renders/<id>.mp4, .jpg (pôster), .vtt e renders/catalogo.json
npm run estudio                       # pré-visualização (Remotion Studio)
```

Máquina fraca: um vídeo por vez, `concurrency: 1`. `TREINAMENTO_NAVEGADOR` aponta um Chrome headless já instalado (senão o
Remotion baixa o dele). Os MP4 não vão para o git.

**Licença do Remotion:** grátis para pessoa física, organização sem fins lucrativos e empresa com fins lucrativos de **até 3
funcionários** (remotion.dev/license e LICENSE.md do repositório). Acima disso, é preciso a licença de empresa (Company License).
Pedir ao dono o número de funcionários da clínica antes de usar em produção.
