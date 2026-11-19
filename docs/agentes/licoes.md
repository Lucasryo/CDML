# Lições de um projeto anterior: o que vale para toda mudança no CDML

Estas lições vêm de outro sistema de clínica feito pelo mesmo autor, em .NET 8 e PostgreSQL. O time viveu cada uma delas.
Aqui ficam só as que valem para o CDML. Não há aqui marca, nome, endereço nem dado do outro projeto, e nada disso entra
neste repositório. Regras de convênio de lá não são verdade para a Lagomar: são hipóteses a confirmar com a clínica.
Quando uma lição bate com uma decisão já registrada em `docs/decisoes/`, vale a decisão do CDML. O que o time aprendeu
no próprio CDML está em [`licoes-do-cdml.md`](licoes-do-cdml.md).

## 1. Como o dono trabalha

### Fala e entrega
- Português do Brasil, direto e curto. Ele lê no celular.
- A resposta vem primeiro, sem rodeio. Termo técnico só com explicação de poucas palavras.
- Entrega amadora é reprovada na hora: PDF feio, captura cortada, texto com cara de IA.
- Pausa pedida é pausa: o time espera e só retoma com uma nova ordem dele.

### Merge e publicação
- Merge só com o OK dele, a cada vez. O fluxo é: PR com CI verde, depois a apresentação do resultado, depois o OK.
- Publicar também é decisão dele, a cada vez. Merge não publica.

### Design
- Branco e limpo, com cores vivas e próprias, pop-outs interativos, animação com função e pouco texto.
- Azul-marinho e cores genéricas de IA são proibidos (ver "Cor proibida" no `CLAUDE.md`).
- Referências citadas por ele: Dinzo, AbacatePay, Visor Finance, Salte, Mercury, Ramp, Stripe, Linear, Attio e Qonto.
- Proposta de design vai em PDF no chat e, se ajudar, com o protótipo navegável. Vídeo só se ele pedir.
- Só chega a ele o que o QA de Design aprovou.

### Dados, acessos e custo
- Só dados fictícios em código, commit, PR e captura.
- Segredo nunca é impresso. Credencial vai por cofre ou formulário seguro, nunca pelo chat.
- Ele corta o que ninguém usa e se irrita com custo invisível. Antes de criar workflow, agendamento ou robô, diga quanto
  ele custa por mês: minutos de Actions, serviço pago ou servidor.

## 2. Jeito de trabalhar

### Organização do time
1. Um pedido completo por agente por rodada. O que se descobre no meio do caminho vai junto no próximo pedido, não em
   mensagens soltas.
2. Divida o trabalho entre agentes livres, em vez de enfileirar tudo num só.

### Antes de afirmar algo
3. Toda mudança responde às quatro lentes (UX, DX, CX e UI). Proposta com mais de um caminho traz a comparação antes da
   recomendação.
4. **Verde não quer dizer funciona.** Antes de dizer "pronto", confira no lugar real:
   - a tela aberta pelo menu;
   - o banco de verdade;
   - a configuração gravada.

   Diga sempre o que **não** foi verificado.
   - Caso real: uma regra passou nos testes e não disparava em produção, porque o prazo dela estava vazio no banco.
5. Tela nova só vale se aparecer no menu real. Fotografe partindo do menu, nunca pelo endereço direto.

### Regras do sistema
6. Função que sai, sai inteira: do menu, das telas, das configurações e dos textos.
7. Uma porta por pergunta. Antes de criar aba ou atalho, procure a tela que já responde.
8. A regra mora na camada de aplicação, com teste, e vale em todas as portas.
   - Caso real: uma operação tinha quatro portas, e a validação feita só na tela deixava três passarem.
9. Convênio é dado, não código.
   - Prazo, forma do número da guia, janela de envio, registro ANS e intervalos ficam no cadastro do convênio.
   - **Campo vazio tem um padrão seguro.** Caso real: o prazo vazio desligava uma trava. A correção foi fazer o vazio
     valer o padrão; só um valor explícito desliga.

### Custo de CI
10. CI custa minutos.
    - Não rode a suíte inteira "para garantir": localmente, use o `--filter` da mudança; a suíte completa é o CI.
    - Use filtros de caminho nos workflows. Atenção: eles não valem para push de tag.
    - Um agendamento a cada 15 minutos vira cerca de 2.000 minutos por mês num repositório privado.

## 3. Erros que custaram caro

### Testes e banco
| Erro | Lição |
|---|---|
| Teste verde com o dado de produção diferente | Confira a configuração real no banco antes de dizer que a regra está no ar. |
| Duas consultas em paralelo no mesmo `DbContext` | Leitura composta é em sequência, ou cada uma no seu escopo. No Blazor Server o contexto vive no circuito: `Task.WhenAll` de leituras é suspeito. Banco em memória esconde o problema; prove no PostgreSQL. |
| Banco de teste diferente do de produção | O PostgreSQL de verdade vê tamanho de coluna, fuso de data e permissão por papel; mudou consulta, migração ou coluna, rode contra ele. |

### Ordem e infraestrutura
| Erro | Lição |
|---|---|
| Mudar a visibilidade do repositório antes de tudo o que depende dele estar pronto | Siga a ordem, máquina por máquina, e só depois mude. |
| Mais de 3 tags no mesmo push | O GitHub não dispara nenhum workflow. Uma tag por push. |
| Deploy desligado à mão e esquecido por dias | Toda trava ou pausa tem prazo e aviso. |
| Serviço novo sem permissão no banco | Papel de banco restrito por serviço precisa de GRANT explícito. |

### Telas e escopo
| Erro | Lição |
|---|---|
| Validação só na tela | A regra vai para o serviço; a tela só avisa antes. |
| Tela que abre vazia ou botão aceso que não faz nada | É tela inacabada. Não entrega. |
| Pedido de uma área entregue em outra | Feature pedida numa área vai naquela área. |
