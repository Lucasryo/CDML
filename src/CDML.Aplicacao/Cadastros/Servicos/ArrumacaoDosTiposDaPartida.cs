using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Servicos;

/// <summary>O que a arrumação faz (na prévia) ou fez: uma linha por tipo e por preço, e as contagens.</summary>
/// <param name="Linhas">"Consulta de X: junta em Y", "  preço Particular R$ 0,00: passa para Y", "desativa", "renomeia para Z".</param>
/// <param name="Juntados">Tipos repetidos desativados depois de passar os preços ao tipo que fica.</param>
/// <param name="Desativados">Tipos sem preço nenhum, desativados.</param>
/// <param name="Renomeados">Tipos que só ganham a caixa de título no nome.</param>
/// <param name="PrecosPassados">Preços vigentes que passam ao tipo que fica (ele não tinha preço naquela tabela).</param>
/// <param name="PrecosMantidos">Preços vigentes que ficam no tipo desativado, porque o que fica já tinha preço naquela tabela.</param>
/// <param name="Pulados">Tipos com agendamento: não são tocados (aviso).</param>
public sealed record ResultadoDaArrumacao(IReadOnlyList<string> Linhas, int Juntados, int Desativados, int Renomeados, int PrecosPassados, int PrecosMantidos, int Pulados)
{
    public bool NadaAFazer => Juntados + Desativados + Renomeados == 0;

    public string Frase(bool previa) => NadaAFazer
        ? "Nada a arrumar nos tipos criados pela partida." + (Pulados > 0 ? $" {Pulados} tipo(s) com agendamento ficaram como estão." : string.Empty)
        : $"{(previa ? "Vai juntar" : "Juntou")} {Juntados} tipo(s) repetido(s) ({PrecosPassados} preço(s) passado(s), {PrecosMantidos} mantido(s) no antigo), "
          + $"{(previa ? "vai desativar" : "desativou")} {Desativados} sem preço e {(previa ? "vai renomear" : "renomeou")} {Renomeados}."
          + (Pulados > 0 ? $" {Pulados} tipo(s) com agendamento ficaram como estão (veja as linhas)." : string.Empty);
}

/// <summary>
/// v95.1 (Chefe, 29/11/2026): arruma o que a conversão da partida da v95 (<see cref="ServicosSemEspecialidade"/>) criou na produção, só
/// nos tipos com CriadoPorNome = <see cref="ServicosSemEspecialidade.Sistema"/>. Comando "arrumar-tipos-da-partida", com prévia, uma vez,
/// com backup e o OK do dono. Para cada tipo ativo criado pela partida:
/// <list type="bullet">
/// <item><b>repete um tipo antigo</b> (mesma natureza, nome semelhante por <see cref="NomeDoTipo"/>): os preços vigentes passam ao antigo
/// onde ele não tem preço vigente naquela tabela (particular ou convênio, e o mesmo profissional); onde tem, vale o do antigo e o do novo
/// fica no histórico do tipo desativado. Depois o novo é desativado. Dois novos repetidos sem antigo: fica o que tem mais preço;</item>
/// <item><b>sem preço nenhum:</b> desativa (o "Retorno" de todos, sem especialidade, fica);</item>
/// <item><b>os demais:</b> só o nome em caixa de título ("Consulta de Cardiologia").</item>
/// </list>
/// Não mexe em agendamento: tipo com agendamento é pulado, com aviso. Nada se apaga; cada mudança tem trilha, no mesmo salvamento.
/// Idempotente: depois de aplicar, a prévia acha zero.
/// </summary>
public static class ArrumacaoDosTiposDaPartida
{
    public const string Comando = "arrumar-tipos-da-partida";

    public const string Acao = "servicos.v95-arrumado";

    public static readonly Autor Sistema = new(null, "Sistema (arrumação dos tipos da partida)");

    public static Task<ResultadoDaArrumacao> PreverAsync(IDadosDoFinanceiro dados, DateOnly hoje, CancellationToken ct = default) =>
        ExecutarAsync(dados, hoje, null, ct);

    /// <summary>Aplica e devolve o que fez. Um salvamento só (o comando ainda abre uma transação em volta).</summary>
    public static Task<ResultadoDaArrumacao> AplicarAsync(IDadosDoFinanceiro dados, DateTimeOffset agora, CancellationToken ct = default) =>
        ExecutarAsync(dados, DateOnly.FromDateTime(agora.Date), agora, ct);

    private static async Task<ResultadoDaArrumacao> ExecutarAsync(IDadosDoFinanceiro dados, DateOnly hoje, DateTimeOffset? agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var aplicar = agora is not null;
        var criador = ServicosSemEspecialidade.Sistema.Nome;

        // Leituras em sequência (o mesmo DbContext). Na aplicação, acompanhadas, para gravar; na prévia, só leitura.
        var tipos = await dados.ListarAsync(aplicar ? dados.Consultar<TipoDeAtendimentoDaAgenda>() : dados.Ler<TipoDeAtendimentoDaAgenda>(), ct).ConfigureAwait(false);
        var novos = tipos.Where(t => t.Ativo && t.CriadoPorNome == criador).OrderBy(t => t.CriadoEm).ThenBy(t => t.Nome, StringComparer.Ordinal).ToList();
        if (novos.Count == 0) return new ResultadoDaArrumacao([], 0, 0, 0, 0, 0, 0);
        var antigos = tipos.Where(t => t.Ativo && t.CriadoPorNome != criador).OrderBy(t => t.CriadoEm).ToList();
        var consultaDePrecos = dados.Ler<PrecoDoParticular>();
        if (aplicar) consultaDePrecos = dados.Consultar<PrecoDoParticular>();
        var precos = await dados.ListarAsync(consultaDePrecos.Where(p => p.TipoDeAtendimentoId != null && p.CodigoDoProcedimento == null), ct).ConfigureAwait(false);
        var idsNovos = novos.Select(t => t.Id).ToList();
        var marcados = (await dados.ListarAsync(dados.Ler<Agendamento>().Where(a => a.TipoDeAtendimentoId != null && idsNovos.Contains(a.TipoDeAtendimentoId.Value))
            .Select(a => a.TipoDeAtendimentoId!.Value), ct).ConfigureAwait(false)).GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count());
        var convenios = (await dados.ListarAsync(
            from cv in dados.Ler<ConvenioDeFaturamento>()
            join cp in dados.Ler<Contraparte>() on cv.ContraparteId equals cp.Id
            select new { cv.Id, cp.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);
        var profissionais = (await dados.ListarAsync(dados.Ler<ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id, x => x.Nome);

        bool Vigente(PrecoDoParticular p) => p.VigenteAte is null || p.VigenteAte >= hoje;
        string Tabela(PrecoDoParticular p) =>
            (p.ConvenioId is { } c ? convenios.GetValueOrDefault(c, "convênio") : "Particular")
            + (p.ProfissionalId is { } prof ? $", só {profissionais.GetValueOrDefault(prof, "um profissional")}" : string.Empty);

        // As chaves (tipo, tabela, profissional) que já têm preço vigente; cresce com o que passa, para nada entrar duas vezes.
        var ocupado = precos.Where(Vigente).Select(p => (p.TipoDeAtendimentoId!.Value, p.ConvenioId, p.ProfissionalId)).ToHashSet();
        var linhas = new List<string>();
        int juntados = 0, desativados = 0, renomeados = 0, passados = 0, mantidos = 0, pulados = 0;

        void Trilha(string acao, string entidade, Guid? id, string resumo)
        {
            if (aplicar) dados.Adicionar(RegistroDeAuditoria.Novo(acao, entidade, id, resumo, null, Sistema, agora!.Value));
        }

        bool Pular(TipoDeAtendimentoDaAgenda t)
        {
            if (marcados.GetValueOrDefault(t.Id) is not (> 0 and var n)) return false;
            linhas.Add($"{t.Nome}: pula, tem {n} agendamento(s) (nada muda neste tipo; veja com a clínica)");
            pulados++;
            return true;
        }

        void Juntar(TipoDeAtendimentoDaAgenda sai, TipoDeAtendimentoDaAgenda fica)
        {
            linhas.Add($"{sai.Nome}: junta em {fica.Nome}");
            foreach (var p in precos.Where(p => p.TipoDeAtendimentoId == sai.Id && Vigente(p)).OrderBy(p => p.ConvenioId is null ? 0 : 1).ThenBy(Tabela, StringComparer.Ordinal))
            {
                var chave = (fica.Id, p.ConvenioId, p.ProfissionalId);
                if (ocupado.Contains(chave))
                {
                    var dele = precos.Where(x => x.TipoDeAtendimentoId == fica.Id && x.ConvenioId == p.ConvenioId && x.ProfissionalId == p.ProfissionalId && Vigente(x))
                        .OrderByDescending(x => x.VigenteDe).FirstOrDefault();
                    linhas.Add($"  preço {Tabela(p)} {Dinheiro.Formatar(p.Valor)}: mantém o de {fica.Nome}"
                               + (dele is null ? string.Empty : $" ({Dinheiro.Formatar(dele.Valor)})") + "; este fica no histórico do tipo desativado");
                    mantidos++;
                    continue;
                }

                linhas.Add($"  preço {Tabela(p)} {Dinheiro.Formatar(p.Valor)}: passa para {fica.Nome}");
                ocupado.Add(chave);
                passados++;
                if (!aplicar) continue;
                p.PassarParaOTipo(sai.Id, fica.Id);
                Trilha("particular.preco-passado", nameof(PrecoDoParticular), p.Id,
                    $"Preço {Tabela(p)} de {Dinheiro.Formatar(p.Valor)} (desde {p.VigenteDe:dd/MM/yyyy}) passou do tipo repetido {sai.Nome} para {fica.Nome}");
            }

            juntados++;
            if (!aplicar) return;
            sai.Desativar(Sistema, agora!.Value);
            Trilha("agenda.tipo-desativado", nameof(TipoDeAtendimentoDaAgenda), sai.Id, $"Tipo de atendimento {sai.Nome} desativado: repetia {fica.Nome}, que fica");
        }

        foreach (var grupo in novos.GroupBy(t => (t.Natureza, NomeDoTipo.Chave(t.Nome))))
        {
            var membros = grupo.ToList();
            var antigo = antigos.FirstOrDefault(t => t.Natureza == grupo.Key.Natureza && NomeDoTipo.Semelhantes(t.Nome, membros[0].Nome));
            // Sem antigo, dois novos repetidos: fica o que tem mais preço vigente (empate: o primeiro criado).
            var fica = antigo ?? membros.OrderByDescending(t => precos.Count(p => p.TipoDeAtendimentoId == t.Id && Vigente(p))).First();
            foreach (var t in membros.Where(t => t != fica))
            {
                if (!Pular(t)) Juntar(t, fica);
            }

            if (antigo is not null || Pular(fica)) continue;
            if (!precos.Any(p => p.TipoDeAtendimentoId == fica.Id) && !(fica.Natureza == TipoDeAgendamento.Retorno && fica.Especialidade is null))
            {
                linhas.Add($"{fica.Nome}: desativa (sem preço nenhum)");
                desativados++;
                if (!aplicar) continue;
                fica.Desativar(Sistema, agora!.Value);
                Trilha("agenda.tipo-desativado", nameof(TipoDeAtendimentoDaAgenda), fica.Id, $"Tipo de atendimento {fica.Nome} desativado: criado pela partida sem preço nenhum");
                continue;
            }

            var parecido = antigos.FirstOrDefault(t => t.Natureza != fica.Natureza && NomeDoTipo.Assunto(t.Nome) is { Length: > 0 } a && a == NomeDoTipo.Assunto(fica.Nome));
            var aviso = parecido is null ? string.Empty : $" (parece {parecido.Nome}, que é {NomeDaNatureza(parecido.Natureza)}: outra natureza, não junta)";
            var titulo = NomeDoTipo.Titulo(fica.Nome);
            if (string.Equals(titulo, fica.Nome, StringComparison.Ordinal))
            {
                if (aviso.Length > 0) linhas.Add($"{fica.Nome}: fica{aviso}");
                continue;
            }

            linhas.Add($"{fica.Nome}: renomeia para {titulo}{aviso}");
            renomeados++;
            if (!aplicar) continue;
            var era = fica.Nome;
            fica.Alterar(titulo, fica.Natureza, fica.DuracaoEmMinutos, fica.Especialidade, fica.CodigoDoProcedimento, fica.InstrucoesDePreparo, Sistema, agora!.Value);
            Trilha("agenda.tipo-alterado", nameof(TipoDeAtendimentoDaAgenda), fica.Id, $"Tipo de atendimento {era} renomeado para {titulo} (caixa do nome)");
        }

        var resultado = new ResultadoDaArrumacao(linhas, juntados, desativados, renomeados, passados, mantidos, pulados);
        if (aplicar && !resultado.NadaAFazer)
        {
            Trilha(Acao, nameof(TipoDeAtendimentoDaAgenda), null, resultado.Frase(previa: false));
            await dados.SalvarAsync(ct).ConfigureAwait(false);
        }

        return resultado;
    }

    private static string NomeDaNatureza(TipoDeAgendamento natureza) => natureza switch
    {
        TipoDeAgendamento.Consulta => "consulta",
        TipoDeAgendamento.Retorno => "retorno",
        TipoDeAgendamento.Exame => "exame",
        TipoDeAgendamento.Sessao => "procedimento ou sessão",
        _ => natureza.ToString().ToLowerInvariant(),
    };
}
