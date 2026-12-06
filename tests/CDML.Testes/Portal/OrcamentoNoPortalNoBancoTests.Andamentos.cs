using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Aplicacao.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Portal;

/// <summary>A barra de passos do portal na lista de orçamentos: o andamento lê os envios dos orçamentos da página.</summary>
public partial class OrcamentoNoPortalNoBancoTests
{
    [FatoComBanco]
    public async Task O_orcamento_mais_antigo_da_pagina_mantem_a_barra_mesmo_com_mais_de_400_envios_mais_novos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDoOrcamentoNoPortal>();
        a.Relogio.Hora = new TimeOnly(8, 0);
        var antigo = await OrcamentoAsync(c, c.Ana);
        (await servico.EnviarAsync(antigo)).Sucesso.Should().BeTrue();

        // Outro orçamento da mesma página recebe 450 envios mais novos (449 cancelados e o último ativo), gravados direto no banco.
        var novo = await OrcamentoAsync(c, c.Ana);
        var autor = new Autor(a.Usuario.Id, a.Usuario.Nome);
        await using (var banco = a.Banco())
        {
            var o = await banco.Set<OrcamentoDoParticular>().Include(x => x.Itens).SingleAsync(x => x.Id == novo);
            for (var i = 0; i < 450; i++)
            {
                var agora = a.Relogio.Agora.AddHours(1).AddSeconds(i);
                var envio = EnvioDoOrcamento.Enviar(o, EnvioDoOrcamento.Hash(EnvioDoOrcamento.GerarToken()), Hoje, autor, agora);
                if (i < 449) envio.Revogar(autor, agora);
                banco.Add(envio);
            }
            await banco.SaveChangesAsync();
        }
        (await a.Banco().Set<EnvioDoOrcamento>().CountAsync()).Should().Be(451);

        var andamentos = (await servico.AndamentosAsync()).PorOrcamento;
        andamentos.Should().ContainKey(antigo, "o orçamento antigo da página ainda tem a barra de passos");
        (andamentos[antigo].Passo, andamentos[antigo].Revogado).Should().Be((PassoDoOrcamentoNoPortal.Enviado, false));
        andamentos[novo].Revogado.Should().BeFalse("o último envio do orçamento novo é o ativo");
    }
}
