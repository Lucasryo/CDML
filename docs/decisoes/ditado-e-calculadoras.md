# Ditado por voz e calculadoras clínicas no atendimento

**Pedido do dono, 22/11/2026**, para a produção de 23/11. Duas funções no atendimento, cada uma com o seu recurso em
Configuração › Recursos, os dois nascendo ligados.

## O que entrou

**Ditado por voz** (recurso `ditado-por-voz`)

- Um botão "Ditar", com microfone, logo abaixo da evolução e do adendo.
- Atalho: Alt+V, com o cursor no campo. Está na lista do "?", em "No atendimento".
- Usa a Web Speech API do navegador (`SpeechRecognition`): pt-BR, contínua, com resultados parciais. O parcial aparece em
  cinza, abaixo do campo. O trecho final entra onde está o cursor, como se a pessoa tivesse digitado. Por isso a evolução
  salva sozinha, como sempre.
- A pontuação falada vira sinal: vírgula, ponto final, ponto e vírgula, dois pontos, interrogação, exclamação, nova linha,
  novo parágrafo, parênteses, reticências e travessão. A regra fica em `PontuacaoDitada`, no domínio, com teste.
- "Ponto" sozinho só vira sinal no fim do trecho ditado ou antes de outro comando. Assim "ponto doloroso" continua escrito.
  "Ponto final" sempre vira sinal.
- Três estados:
  - **parado:** só o botão;
  - **ouvindo:** um ponto pulsa devagar, com a frase "Ouvindo"; o ponto fica parado com "reduzir movimento";
  - **sem permissão:** a frase diz como permitir o microfone pelo cadeado ao lado do endereço.
- Sem suporte no navegador (Firefox, por exemplo), o botão não aparece e nenhum erro é mostrado.

**Calculadoras** (recurso `calculadoras-clinicas`)

- O botão "Calculadoras" fica no título do cartão da evolução. Ele abre um pop-out grande com cinco calculadoras:
  - **IMC:** peso ÷ altura², com a faixa da OMS para adulto;
  - **Dose por peso:** mg/kg × kg, com dose máxima opcional; quando a conta passa da máxima, o resultado fica nela, com aviso;
  - **Clearance de creatinina:** Cockcroft-Gault, × 0,85 na mulher, com aviso abaixo de 30 mL/min;
  - **Idade gestacional pela DUM e DPP:** regra de Naegele, DUM + 280 dias;
  - **Superfície corporal:** Mosteller.
- As fórmulas ficam em `CalculadorasClinicas`, no domínio, com a fonte citada e testes de valores conhecidos.
- O que o atendimento sabe vem preenchido: o peso digitado na evolução, a altura medida, a idade e o sexo da ficha.
- O que ele não sabe fica em branco. Sem o sexo, o clearance não é calculado e a tela pede para escolher: o 0,85 muda a
  dose, então o sistema não chuta.
- A conta é feita enquanto a pessoa digita. Campo em branco só aparece em "Preencha … para calcular". Valor fora da faixa
  mostra a frase junto do campo.
- "Inserir na evolução" põe o texto com a fórmula e os valores numa linha própria, no fim da evolução.
- O pop-out traz a linha "Apoio ao cálculo; confira antes de prescrever."

**Como encaixa sem colidir com a evolução**

Os dois são componentes à parte: `Ditado/BotaoDeDitado` e `Calculadoras/Calculadoras`. Eles escrevem no campo pelo evento
"input" do navegador (`cdml-ditado.js`). A lógica da evolução, a gravação e os modelos não mudaram.

Na tela do atendimento, as mudanças são três:

- uma linha para cada componente;
- duas leituras de recurso, junto com a do mapa;
- um campo a mais no atendimento: o sexo da ficha, opcional, no fim do registro.

## As quatro lentes

### 🧑‍💻 UX: quem usa

- O médico dita sem tirar a mão do mouse, ou aperta Alt+V. Vê o que está sendo entendido, em cinza, antes de virar texto.
- A calculadora abre já com o peso e a altura do atendimento: um clique e o IMC aparece. Mais um clique e o resultado vai para
  a evolução.
- Erro diz o que fazer: falta de permissão do microfone, sexo não informado e valores fora da faixa.
- No celular, o pop-out ocupa a tela e os campos ficam em uma coluna. Confirmado em 390, 1024 e 1366 pelo robô.

### 🛠️ DX: quem mantém

- Uma regra, um lugar: as fórmulas e a pontuação ficam no domínio, com teste. As telas só desenham.
- Testes:
  - `CalculadorasClinicasTests` e `PontuacaoDitadaTests`, de domínio;
  - `VozECalculadorasTelaTests`, em bUnit;
  - o robô `VozECalculadorasTests`, que confere o microfone aparecer ou não conforme o navegador, as calculadoras e a
    inserção na evolução.
- A fala em si não é testada, porque o navegador sem cabeça não tem microfone.
- Nenhuma migração.

### 🤝 CX: a clínica como cliente

- **Custo zero:** não há serviço pago nem servidor nosso para a voz.
- **Atenção, LGPD:** o reconhecimento é do navegador. No Chrome e no Edge, o áudio do ditado vai ao serviço de voz do Google
  ou da Microsoft, por conta do navegador e não do sistema. O que o médico dita é dado de saúde.
  - A dica do botão e a descrição do recurso dizem isso.
  - O CLAUDE.md, em CX 5, pede decisão registrada da direção para envio a terceiro.
  - O recurso nasce ligado, por pedido do dono. **Fica com o dono confirmar que aceita esse envio**, ou desligar o recurso
    em Configuração › Recursos até decidir.
- Calculadora é apoio, não prescrição: o aviso está no pop-out e cada texto inserido traz a fórmula usada.

### 🎨 UI: a tela em si

- Botão "Ditar" de texto, discreto, abaixo do campo. "Calculadoras" é um botão secundário compacto no título do cartão.
- Pop-out grande do design system, com uma ação principal: "Inserir na evolução". Ela fica desligada até haver resultado.
- O resultado tem o valor em destaque e a conta embaixo, em texto corrido. O alerta é um aviso de atenção.
- O ponto vermelho é a única cor nova de estado, com o token de erro. Os espaços usam a grade de 8, por tokens.
- Ícones novos: `microfone` e `calculadora`, nas versões linha e cheia.
