# Padrão TISS: schemas oficiais, validador e exemplos

A regra (o que cada campo é, de onde vem, o que é obrigatório) está em
[`docs/faturamento/tiss.md`](../../docs/faturamento/tiss.md). Esta pasta tem a prova:

| Caminho | O que é |
|---|---|
| `xsd/` | Os schemas oficiais da versão **4.03.00**, sem nenhuma alteração |
| `validar.py` | Valida um XML contra esses schemas e confere o hash |
| `exemplos/` | XML fictícios válidos; `exemplos/invalidos/` tem os que **devem** ser recusados |

## Validar um arquivo

```bash
pip install lxml                                   # uma vez; o Python não valida XSD sozinho
python3 tools/tiss/validar.py arquivo.xml          # schema + hash
python3 tools/tiss/validar.py tools/tiss/exemplos/*.xml
python3 tools/tiss/validar.py --sem-hash arquivo.xml
python3 tools/tiss/validar.py --mostrar-hash arquivo.xml
```

Saída 0 = tudo válido; 1 = algum inválido (diz a linha e o motivo); 2 = uso errado ou `lxml` ausente.
O validador não acessa a internet: os schemas são lidos desta pasta.

A raiz `mensagemTISS` (arquivo de lote, o do upload no portal) é validada contra
`tissV4_03_00.xsd`; as raízes de web service (`loteGuiasWS` e afins), contra
`tissWebServicesV4_03_00.xsd`. A regra do hash está no cabeçalho do `validar.py` e na seção 3 do
documento.

## Exemplos

Todos fictícios: CNPJ `00.123.456/0001-49` (raiz 00.1xx, dígitos verificadores calculados), registro
ANS `000000`, carteiras `0000000000000001` a `…3`, conselho `0000001`/`0000002`, nomes inventados,
CNES `9999999` (o valor que o padrão manda usar quando o prestador não tem CNES). Os códigos de
procedimento são da TUSS (tabela 22, versão 202609); os valores, inventados.

| Arquivo | Conteúdo | Resultado esperado |
|---|---|---|
| `exemplos/guia-consulta.xml` | Lote com uma guia de consulta | válido |
| `exemplos/guia-sp-sadt.xml` | Lote com uma guia SP/SADT de exames (dois itens), com autorização, senha e número da guia na operadora | válido |
| `exemplos/lote-consultas.xml` | Lote com duas guias de consulta (uma de retorno com valor zero) | válido |
| `exemplos/invalidos/lote-consulta-e-sp-sadt.xml` | Consulta e SP/SADT **no mesmo lote** | **inválido**: o schema aceita um só tipo de guia por lote |
| `exemplos/invalidos/hash-errado.xml` | Estrutura válida com hash errado | **inválido**: hash não confere (na operadora, glosa 5014) |

Uma guia não é validada sozinha: no schema, `guiaConsulta` e `guiaSP-SADT` só existem dentro de um
lote (`mensagemTISS` → `loteGuias` → `guiasTISS`). Por isso cada exemplo de guia é um lote com ela.

## Fonte e licença dos schemas

- **Fonte:** Agência Nacional de Saúde Suplementar (ANS), Padrão TISS — versão Setembro/2026,
  Componente de Comunicação 04.03.00, arquivo `PadroTISSComunicao_202511.zip`, pasta
  `Padrão TISS Comunicação 040300`, baixado em 13/11/2026 de
  <https://www.gov.br/ans/pt-br/assuntos/prestadores/padrao-para-troca-de-informacao-de-saude-suplementar-2013-tiss/padrao-tiss-setembro-2026>.
- **Licença:** o portal da ANS declara, no rodapé, que "todo o conteúdo deste site está publicado sob
  a licença Creative Commons Atribuição-SemDerivações 3.0 Não Adaptada"
  ([CC BY-ND 3.0](https://creativecommons.org/licenses/by-nd/3.0/deed.pt_BR)). Isso permite copiar e
  redistribuir **com atribuição e sem modificação**. Por isso:
  - **não edite nenhum arquivo de `xsd/`** — nem formatação, nem fim de linha, nem codificação
    (`.gitattributes` e `.editorconfig` desta pasta protegem os bytes);
  - versão nova do padrão entra como pasta nova ou substituição inteira, com as somas abaixo atualizadas.
- **`xmldsig-core-schema.xsd`** é do W3C (assinatura digital XML), redistribuído pela ANS no mesmo
  pacote; o próprio arquivo traz o aviso de copyright e a licença (W3C Software License).
- A aplicação da licença do portal aos arquivos de schema é leitura nossa do aviso do rodapé; a ANS
  não publica, nos arquivos, um aviso específico de uso.

Somas SHA-256 dos arquivos como vieram da ANS:

```text
8567690a0eb05b9681fdc575ca7c867f75bf5cb33573175b8d333617ef035221  tissAssinaturaDigital_v1.01.xsd
83a24d606620cd3907c5cd574a71bf9c4411a2ec9e0510979f44293fe7c5956a  tissComplexTypesV4_03_00.xsd
587f0b6bac24175c50635ede52356cab00ff1ae28b550adc42e3a7f03cf605c7  tissGuiasV4_03_00.xsd
d854debf58ac2d96194f72db95315ef2d102de57aeaf0388512f242824fdc794  tissSimpleTypesV4_03_00.xsd
d4c421c7e3cf936551b70d6bd794a419867b6daea554d557b4d928363c54044c  tissV4_03_00.xsd
3044f18d2e984910c7670e3357724c2f5798d64cc4ab5919094389a3f01bce02  tissWebServicesV4_03_00.xsd
b6388292d746c6cc8f932ce3b6bf7c7fc0bf6cba58ec385b38988887bcf5fdbb  xmldsig-core-schema.xsd
```

Conferir: `cd tools/tiss/xsd && sha256sum -c` com as linhas acima.

Os WSDL dos web services (no mesmo pacote da ANS) não foram trazidos: o envio eletrônico ficou para
depois. Os schemas de monitoramento (01.06.00) são das operadoras para a ANS e não interessam à clínica.
