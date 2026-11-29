using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Servicos;

/// <summary>
/// v95 (dono, 29/11/2026: "quero PROFISSIONAL e o tipo de atendimento é o que selecionar, sem isso de especialidade"). A tela não tem
/// mais especialidade: tudo o que se marca é um tipo de atendimento com preço próprio. Esta conversão roda uma vez, na partida e com
/// trilha, para o preço antigo por especialidade não sumir da escolha:
/// <list type="bullet">
/// <item>a especialidade com preço de consulta (ou ativa) e sem tipo de consulta ganha o tipo "Consulta de {nome}";</item>
/// <item>a especialidade com preço de retorno ganha o tipo "Retorno de {nome}"; sem tipo de retorno algum, entra o "Retorno";</item>
/// <item>o preço antigo é copiado para cada tipo de consulta ou retorno da especialidade que não tem preço próprio naquela tabela,
/// com a mesma vigência (exceções de profissional inclusive).</item>
/// </list>
/// Nada se apaga: o preço antigo fica, para os agendamentos antigos sem tipo. A marca de "já rodou" é o registro de auditoria
/// <see cref="Acao"/> (sem coluna nova).
/// </summary>
public static class ServicosSemEspecialidade
{
    public const string Acao = "servicos.v95-convertido";

    public static readonly Autor Sistema = new(null, "Sistema (serviços sem especialidade)");

    /// <summary>Quantos tipos de atendimento a conversão criou (0 quando já rodou ou não havia o que converter).</summary>
    public static async Task<int> RodarAsync(IDadosDoFinanceiro dados, DateTimeOffset agora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (await dados.ExisteAsync(dados.Ler<RegistroDeAuditoria>().Where(r => r.Acao == Acao), ct).ConfigureAwait(false)) return 0;

        var hoje = DateOnly.FromDateTime(agora.Date);
        var especialidades = await dados.ListarAsync(dados.Ler<EspecialidadeDaClinica>(), ct).ConfigureAwait(false);
        var tipos = await dados.ListarAsync(dados.Consultar<TipoDeAtendimentoDaAgenda>().Where(t => t.Local != LocalDoAtendimento.EmParceria), ct).ConfigureAwait(false);
        var legados = await dados.ListarAsync(dados.Ler<PrecoDoParticular>().Where(p => p.TipoDeAtendimentoId == null && p.Especialidade != null && p.CodigoDoProcedimento == null
            && (p.Tipo == TipoDeAgendamento.Consulta || p.Tipo == TipoDeAgendamento.Retorno) && (p.VigenteAte == null || p.VigenteAte >= hoje)), ct).ConfigureAwait(false);
        var proprios = await dados.ListarAsync(dados.Ler<PrecoDoParticular>().Where(p => p.TipoDeAtendimentoId != null && p.CodigoDoProcedimento == null)
            .Select(p => new { Tipo = p.TipoDeAtendimentoId!.Value, p.ConvenioId, p.ProfissionalId }), ct).ConfigureAwait(false);
        var comPreco = proprios.Select(p => (p.Tipo, p.ConvenioId, p.ProfissionalId)).ToHashSet();

        var nomes = new List<string>();
        foreach (var nome in especialidades.Where(e => e.Ativa).Select(e => e.Nome).Concat(legados.Select(p => p.Especialidade!)))
        {
            if (!nomes.Any(n => EspecialidadeDaClinica.MesmoNome(n, nome))) nomes.Add(nome.Trim());
        }

        var criados = 0;
        var copiados = 0;
        foreach (var especialidade in nomes)
        {
            foreach (var natureza in new[] { TipoDeAgendamento.Consulta, TipoDeAgendamento.Retorno })
            {
                var antigos = legados.Where(p => p.Tipo == natureza && EspecialidadeDaClinica.MesmoNome(p.Especialidade, especialidade)).ToList();
                if (natureza == TipoDeAgendamento.Retorno && antigos.Count == 0) continue;
                var daEspecialidade = tipos.Where(t => t.Ativo && t.Natureza == natureza && EspecialidadeDaClinica.MesmoNome(t.Especialidade, especialidade)).ToList();
                if (daEspecialidade.Count == 0)
                {
                    if (natureza == TipoDeAgendamento.Consulta && antigos.Count == 0
                        && tipos.Any(t => t.Natureza == natureza && EspecialidadeDaClinica.MesmoNome(t.Especialidade, especialidade)))
                    {
                        continue; // a clínica desativou o tipo de consulta desta especialidade e não há preço: fica como está
                    }

                    var novo = TipoDeAtendimentoDaAgenda.Criar(NomeLivre(natureza, especialidade, tipos), natureza, 30, especialidade, null, null, Sistema, agora);
                    dados.Adicionar(novo);
                    tipos.Add(novo);
                    daEspecialidade.Add(novo);
                    criados++;
                    dados.Adicionar(RegistroDeAuditoria.Novo("agenda.tipo-criado", nameof(TipoDeAtendimentoDaAgenda), novo.Id,
                        $"Tipo de atendimento {novo.Nome} ({novo.DuracaoEmMinutos} min), criado a partir da especialidade {especialidade}", null, Sistema, agora));
                }

                foreach (var tipo in daEspecialidade)
                {
                    foreach (var antigo in antigos.Where(p => !comPreco.Contains((tipo.Id, p.ConvenioId, p.ProfissionalId))))
                    {
                        var copia = PrecoDoParticular.Criar(natureza, null, antigo.ProfissionalId, antigo.Descricao, antigo.Valor, antigo.VigenteDe, Sistema, agora,
                            null, tipo.Id, antigo.ConvenioId);
                        if (antigo.VigenteAte is { } ate) copia.Encerrar(ate, Sistema, agora);
                        dados.Adicionar(copia);
                        copiados++;
                        dados.Adicionar(RegistroDeAuditoria.Novo("particular.preco-incluido", nameof(PrecoDoParticular), copia.Id,
                            $"Preço de {tipo.Nome} copiado do preço por especialidade ({especialidade}): {Dinheiro.Formatar(copia.Valor)} desde {copia.VigenteDe:dd/MM/yyyy}", null, Sistema, agora));
                    }

                    // A mesma tabela não recebe a cópia duas vezes (duas vigências antigas da mesma chave entram, o par é marcado depois).
                    foreach (var antigo in antigos) comPreco.Add((tipo.Id, antigo.ConvenioId, antigo.ProfissionalId));
                }
            }
        }

        if (!tipos.Any(t => t.Ativo && t.Natureza == TipoDeAgendamento.Retorno))
        {
            var retorno = TipoDeAtendimentoDaAgenda.Criar(NomeLivre(TipoDeAgendamento.Retorno, null, tipos), TipoDeAgendamento.Retorno, 30, null, null, null, Sistema, agora);
            dados.Adicionar(retorno);
            criados++;
            dados.Adicionar(RegistroDeAuditoria.Novo("agenda.tipo-criado", nameof(TipoDeAtendimentoDaAgenda), retorno.Id,
                $"Tipo de atendimento {retorno.Nome} ({retorno.DuracaoEmMinutos} min): o retorno é um tipo comum, com o próprio preço", null, Sistema, agora));
        }

        dados.Adicionar(RegistroDeAuditoria.Novo(Acao, nameof(TipoDeAtendimentoDaAgenda), null,
            $"Serviços sem especialidade: {criados} tipo(s) de atendimento criado(s) e {copiados} preço(s) copiado(s) do preço por especialidade", null, Sistema, agora));
        await dados.SalvarAsync(ct).ConfigureAwait(false);
        return criados;
    }

    /// <summary>"Consulta de cardiologia", "Retorno de cardiologia" ou "Retorno"; se o nome já é de outro tipo ativo, ganha o tipo no fim.</summary>
    private static string NomeLivre(TipoDeAgendamento natureza, string? especialidade, IReadOnlyList<TipoDeAtendimentoDaAgenda> tipos)
    {
        var inicio = natureza == TipoDeAgendamento.Retorno ? "Retorno" : "Consulta";
        var nome = especialidade is null ? inicio : $"{inicio} de {char.ToLowerInvariant(especialidade[0])}{especialidade[1..]}";
        if (nome.Length > TipoDeAtendimentoDaAgenda.NomeMaximo) nome = nome[..TipoDeAtendimentoDaAgenda.NomeMaximo].TrimEnd();
        for (var n = 2; tipos.Any(t => t.Ativo && string.Equals(t.Nome.Trim(), nome, StringComparison.OrdinalIgnoreCase)); n++)
        {
            var sufixo = $" ({n})";
            nome = (nome.Length + sufixo.Length > TipoDeAtendimentoDaAgenda.NomeMaximo ? nome[..(TipoDeAtendimentoDaAgenda.NomeMaximo - sufixo.Length)] : nome.Split(" (")[0]) + sufixo;
        }

        return nome;
    }
}
