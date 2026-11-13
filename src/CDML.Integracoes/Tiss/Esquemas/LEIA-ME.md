# XSD do Padrão TISS

Esquemas oficiais da ANS, **Componente de Comunicação 04.03.00** (prestador ↔ operadora), sem nenhuma alteração.

- Origem: ZIP público da ANS, `PadroTISSComunicao_202511.zip`, na página do Padrão TISS
  (gov.br/ans › Prestadores › Padrão TISS), baixado em 13/11/2026.
- Versão vigente segundo a pesquisa do Guia TISS (Padrão TISS Setembro/2026): 4.03.00, limite de implantação
  30/06/2026.
- Ficam como recurso embutido de `CDML.Integracoes` (`tiss/4.03.00/<arquivo>`), para validar sem internet.
- Para trocar de versão: crie a pasta da versão nova com os arquivos do ZIP da ANS, inclua no `.csproj` e aponte
  `EsquemasTiss`. Os XSD não se editam.

`xmldsig-core-schema.xsd` é o esquema da W3C para assinatura XML, distribuído pela ANS no mesmo ZIP.
