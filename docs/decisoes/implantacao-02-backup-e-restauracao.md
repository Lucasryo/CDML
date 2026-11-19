# Implantação 02: backup diário fora das duas máquinas e restauração testada

**Situação:** desenho entregue pela frente de servidor; nada instalado.

## O que ficou decidido

- **pgBackRest** num armazenamento de objetos compatível com S3, **em outro provedor ou outra
  região**, com o repositório **cifrado** (AES-256) por uma frase que fica também num cofre fora
  das máquinas.
- **Completa aos domingos, diferencial nos outros dias (02:30), WAL contínuo** (um segmento por
  minuto no mínimo). Guarda 4 semanas de completas.
- **Ensaio de restauração todo mês, na reserva**, numa pasta temporária e num soquete próprio:
  restaura o último backup, sobe um PostgreSQL de ensaio, confere tabelas, usuários e a última
  linha da trilha, anota o tempo e apaga tudo. Falha vira alerta.
- **Backup antes de toda atualização** (o `atualizar-aplicacao.sh` não segue se o backup falhar).
- **Homologação nunca recebe backup da produção**: lá só existe a clínica fictícia.

## Opções comparadas

| | pgBackRest + WAL em armazenamento externo (escolhido) | `pg_dump` diário por cron | Fotografia de disco do provedor |
|---|---|---|---|
| 🧑‍💻 UX | desastre: perde ~1 min | desastre: perde até 24 h de lançamento | desastre: perde até a última fotografia; se o provedor cair, a fotografia vai junto |
| 🛠️ DX | uma ferramenta madura, um arquivo de configuração, restauração a qualquer ponto no tempo; o ensaio é um script | o mais simples; restaurar é rápido em banco pequeno | nada para manter, mas não se testa restauração sem o provedor |
| 🤝 CX | armazenamento barato; cifra do lado da clínica (o provedor do balde não lê o dado de saúde) | barato; perda de um dia de faturamento é inaceitável com dinheiro | já pago na VPS, mas fica no mesmo provedor das duas máquinas: não atende "fora das duas" |
| 🎨 UI | nada na tela | nada | nada |

O `pg_dump` não some: a **exportação completa em formato aberto** (regra CX 3) continua sendo
assunto do produto, em tela, para a clínica. Aqui é a cópia de segurança da operação.

## As quatro lentes

- 🧑‍💻 **UX:** no pior caso (as duas máquinas perdidas), a clínica perde cerca de um minuto de
  lançamentos e fica fora de 2 a 4 horas.
- 🛠️ **DX:** `deploy/postgres/pgbackrest.conf.exemplo`, `systemd/cdml-backup.*`,
  `scripts/testar-restauracao.sh`; nenhum segredo no repositório; o ensaio diz em uma linha se
  passou e quanto tempo levou.
- 🤝 **CX:** custo declarado (armazenamento de objetos pago por volume). A **frase de cifra é o
  item mais crítico**: perdida, o backup não abre. Ela é guardada num cofre fora das máquinas,
  junto com a chave do armazenamento. Dado de saúde fora do Brasil exige decisão da direção
  (LGPD, transferência internacional): prefira armazenamento com região no Brasil.
- 🎨 **UI:** nenhuma.

## E no pacote Windows

O pacote de demonstração não tem servidor: lá a cópia é um `pg_dump` diário, antes de toda versão nova e sob pedido,
numa pasta que pode apontar para fora do computador, com a restauração em dois cliques
([`demonstracao-windows.md`](../demonstracao-windows.md#cópia-de-segurança-e-restauração-f4-do-mapa-do-que-falta)).
Perde até um dia, como a coluna do `pg_dump` acima; serve à demonstração e ao computador único, não à produção.

## Não verificado

- Nenhum backup real foi feito: o pacote foi conferido por sintaxe, não rodado.
- O tamanho do banco e, portanto, o tempo real de restauração: o primeiro ensaio mede.
