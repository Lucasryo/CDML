namespace CDML.Aplicacao.Recepcao;

/// <summary>A agenda impressa (dono, 25/11/2026): a mesma grade da tela, em linhas de papel (<see cref="RegrasDaFolhaDaAgenda"/>).</summary>
public sealed partial class ConsultasDaRecepcao
{
    public async Task<FolhaDaAgenda?> FolhaDaAgendaAsync(PedidoDaFolhaDaAgenda pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var recepcao = Usuario.Pode(PermissoesDaRecepcao.Ver);
        var gestao = Usuario.Pode(Consultorio.PermissoesDoConsultorio.VerTodos);
        var profissional = pedido.ProfissionalId;
        if (!recepcao && !gestao)
        {
            // O profissional imprime só a própria agenda (a mesma da Minha agenda), sem a situação do pagamento.
            ExigirLeitura(PermissoesDaRecepcao.VerPropriaAgenda);
            var eu = await Consultorio.ProfissionalEmVista.DoUsuarioAsync(Dados, Usuario, ct).ConfigureAwait(false);
            if (eu is not { } meu || (profissional is { } pedido1 && pedido1 != meu.Id))
            {
                return null;
            }

            profissional = meu.Id;
        }

        var comPagamento = recepcao || gestao;
        if (pedido.Semana)
        {
            if (profissional is not { } id || await MontarSemanaAsync(id, pedido.Inicio, FiltroDaAgenda.Nenhum, ct).ConfigureAwait(false) is not { } semana
                || semana.Colunas.Count == 0)
            {
                return null;
            }

            var c = semana.Colunas[0];
            var pagina = new PaginaDaAgenda(c.ProfissionalId, c.Profissional, c.Especialidade, semana.Colunas.Select(d => RegrasDaFolhaDaAgenda.Dia(d, comPagamento)).ToList());
            return new FolhaDaAgenda(pedido.Inicio, pedido.Inicio.AddDays(6), true, comPagamento, [pagina]);
        }

        var dia = await MontarDiaAsync(pedido.Inicio, new FiltroDaAgenda { Profissionais = profissional is { } p ? [p] : [] }, ct).ConfigureAwait(false);
        if (profissional is not null && dia.Colunas.Count == 0)
        {
            return null;
        }

        // Todos: um profissional por página, só quem atende no dia ou tem horário marcado.
        var colunas = profissional is null ? dia.Colunas.Where(RegrasDaFolhaDaAgenda.EntraNoDiaDeTodos) : dia.Colunas;
        var paginas = colunas.Select(c => new PaginaDaAgenda(c.ProfissionalId, c.Profissional, c.Especialidade, [RegrasDaFolhaDaAgenda.Dia(c, comPagamento)])).ToList();
        return new FolhaDaAgenda(pedido.Inicio, pedido.Inicio, false, comPagamento, paginas);
    }
}
