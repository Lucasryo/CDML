# Prévia e capturas pelo menu

Para conferir tela **pelo menu de verdade** (não pela rota), em 1366, 1024 e 1920, com os dados fictícios da prévia
(`src/CDML.Web/Previa`). Roda a partir de qualquer worktree; cada prévia tem porta, banco e pasta próprios, então várias
frentes rodam ao mesmo tempo. Não precisa de Docker, pwsh nem Node: o Chromium vem do próprio pacote do Playwright dos robôs.

## 1. Subir a prévia

```bash
tools/previa.sh                    # compila, sobe numa porta livre, entra como a gestora fictícia; imprime a porta
tools/previa.sh --sem-compilar     # se a worktree já está compilada (mais rápido)
tools/previa.sh --listar           # as prévias de pé desta worktree
tools/previa.sh --parar <porta>    # derruba e apaga o banco dela
```

Leva ~1 min. O estado fica em `TestResults/previa/<porta>/` (fora do git): `servidor.log` (erro de tela aparece aqui),
`acesso.txt` (como entrar à mão no navegador) e a sessão da gestora. Para o código do aplicativo ao entrar à mão:
`python3 tools/codigo-do-aplicativo.py TestResults/previa/<porta>/chave.txt`.

## 2. Capturar pelo menu

```bash
tools/capturar-pelo-menu.sh --porta <porta> --saida /caminho/das/capturas \
  "Recepção > Recepção do dia" "Recepção > Agenda" "Financeiro > Contas a pagar"

tools/capturar-pelo-menu.sh --porta <porta> --saida /caminho --larguras 1366,1024 --lista caminhos.txt
```

- O caminho é **Setor > Função**, com os nomes como aparecem na navegação por setor (25/11/2026): o setor do trilho e a função
  da barra do setor. Só o setor ("Início") também vale. Os nomes de antes (Particular, Cadastros, Caixa do dia) ainda valem.
- Clica como uma pessoa: o setor no trilho (abaixo de 1024, na barra de baixo ou na gaveta "Setores") e a função na barra; se a
  função não coube, abre o "Mais".
- PNG da página inteira em `<saida>/<largura>/<modulo-item>.png`, e `<saida>/resumo.txt` com uma linha por captura.
- **Item fora do menu** (ou só como "fase 2"): a linha diz `FALHA`, lista os itens que o menu tem, salva
  `*.FALHA.png` e o script sai com código 1. As outras capturas continuam.
- A sessão vencida é refeita sozinha (senha e código do aplicativo da gestora fictícia).

## Detalhes

- Os passos moram em `tests/CDML.Robos/Ferramentas/PreviaECapturas.cs`, como "testes" ligados por `CDML_FERRAMENTA`
  (pulados no `dotnet test` de sempre e no CI). Reaproveitam o primeiro acesso e o Playwright dos robôs.
- O PostgreSQL é o local (`tools/postgres-local.sh`), um banco `cdml_previa_<worktree>_<porta>` por prévia.
- Tudo é fictício: a gestora, a senha e a chave do aplicativo nascem num banco descartável.
- Capture com a worktree compilada na versão que você quer ver: depois de mudar código, `tools/previa.sh --parar` e suba de novo.
