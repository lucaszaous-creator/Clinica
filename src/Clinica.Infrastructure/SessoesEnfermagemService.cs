using Clinica.Domain.Entities;
using Clinica.Domain;
using Clinica.Application.Tablet;
using Microsoft.EntityFrameworkCore;

namespace Clinica.Infrastructure;

/// <summary>
/// Fila exclusiva da enfermagem; mantém sessões concluídas com evolução faltante. A enfermeira evolui DIAS depois, então
/// nada sai da fila por tempo (dez/2026, decisão do dono). Sai só por ação da recepção: Cancelado e Faltou (o filtro de
/// situação), Remarcar (o horário muda de data e só reaparece no dia novo) e a remarcação feita criando um horário NOVO
/// em vez de usar Remarcar (<see cref="RemarcadoPorHorarioNovo"/>). Tudo é lido na hora: quando a recepção resolve, a fila
/// muda na próxima leitura, sem gravar nada aqui. As pendências começam em
/// <see cref="SessoesEnfermagemNaTela.PendenciasDesde"/> (o anterior fica em "Todas").
/// </summary>
public sealed class SessoesEnfermagemService(ClinicaDbContext db, DateOnly? pendenciasDesde = null) : ISessoesEnfermagem
{
    /// <summary>O corte em vigor: o de <see cref="SessoesEnfermagemNaTela.PendenciasDesde"/>; os testes com o relógio de set/2026 passam outro.</summary>
    private readonly DateOnly corteDasPendencias = pendenciasDesde ?? SessoesEnfermagemNaTela.PendenciasDesde;

    public async Task<SessoesEnfermagemPagina> ListarAsync(int usuarioId, FiltroSessoesEnfermagem filtro,
        DateOnly hoje, CancellationToken ct = default)
    {
        var usuario = await db.Usuarios.AsNoTracking().SingleOrDefaultAsync(u => u.Id == usuarioId, ct);
        if (usuario is not { Ativo: true, Perfil: PerfilAcesso.Enfermagem }
            || !usuario.Pode(Permissao.VerAgenda | Permissao.VerProntuario | Permissao.RegistrarEvolucaoEnfermagem))
            throw new UnauthorizedAccessException("Esta lista é exclusiva do perfil Enfermagem.");
        if (filtro is null || filtro.Pagina is < 0 or > 10000 || filtro.Inicio > filtro.Fim
            || filtro.Fim == DateOnly.MaxValue || filtro.Paciente?.Length > 120
            || filtro.Medico?.Length > 120 || filtro.Situacao?.Length > 20)
            throw ErroFormularioTablet.Criar("Confira os filtros da agenda da enfermagem.");
        var inicioHoje = hoje.ToDateTime(TimeOnly.MinValue);
        var amanha = inicioHoje.AddDays(1);
        var corte = corteDasPendencias.ToDateTime(TimeOnly.MinValue);
        var consulta = Remarcados(db, db.Agendamentos.AsNoTracking()
            .Where(a => (a.ModalidadePrevista == ModalidadeAtendimento.BsvApenas || a.ModalidadePrevista == ModalidadeAtendimento.BsvComAcupuntura)
                && (a.Status == StatusAgendamento.Agendado || a.Status == StatusAgendamento.Realizado)), false)
            .Select(a => new { a.Id, a.PacienteId, Paciente = a.Paciente!.Nome, a.DataHora,
                Medico = a.Profissional!.Nome, Modalidade = a.ModalidadePrevista, a.AtendimentoId,
                ChegadaRegistrada = db.EvolucoesEnfermagem.Any(e => e.AgendamentoId == a.Id && e.FaseAtendimento == "Chegada"
                    && e.CanceladaEm == null && !db.EvolucoesEnfermagem.Any(r => r.RetificaEvolucaoId == e.Id && r.CanceladaEm == null)),
                AposAplicacaoRegistrada = db.EvolucoesEnfermagem.Any(e => e.AgendamentoId == a.Id && e.FaseAtendimento == "AposAplicacao"
                    && e.CanceladaEm == null && !db.EvolucoesEnfermagem.Any(r => r.RetificaEvolucaoId == e.Id && r.CanceladaEm == null)),
                RegistroLegado = !db.EvolucoesEnfermagem.Any(e => e.AgendamentoId == a.Id && e.FaseAtendimento != null)
                    && db.EvolucoesEnfermagem.Any(e => e.AgendamentoId == a.Id && e.FaseAtendimento == null
                    && e.CanceladaEm == null && !db.EvolucoesEnfermagem.Any(r => r.RetificaEvolucaoId == e.Id && r.CanceladaEm == null)),
                Concluida = a.FimAtendimentoEm != null,
                PresencaNaoConfirmada = a.DataHora < inicioHoje && a.Status == StatusAgendamento.Agendado && a.ChegadaEm == null });
        consulta = filtro.Situacao switch
        {
            "DiaEPendentes" => consulta.Where(a => a.DataHora >= inicioHoje && a.DataHora < amanha || a.DataHora >= corte && a.DataHora < inicioHoje && !a.RegistroLegado && (!a.ChegadaRegistrada || !a.AposAplicacaoRegistrada)),
            "Hoje" => consulta.Where(a => a.DataHora >= inicioHoje && a.DataHora < amanha),
            "Pendentes" => consulta.Where(a => !a.RegistroLegado && (!a.ChegadaRegistrada || !a.AposAplicacaoRegistrada) && a.DataHora >= corte && a.DataHora < amanha),
            "Registradas" => consulta.Where(a => a.RegistroLegado || a.ChegadaRegistrada && a.AposAplicacaoRegistrada),
            "Todas" => consulta,
            _ => throw ErroFormularioTablet.Criar("Escolha uma situação válida.")
        };
        if (filtro.Inicio is {} desde) consulta = consulta.Where(a => a.DataHora >= desde.ToDateTime(TimeOnly.MinValue));
        if (filtro.Fim is {} ate) { var limite = ate.AddDays(1).ToDateTime(TimeOnly.MinValue); consulta = consulta.Where(a => a.DataHora < limite); }
        if (!string.IsNullOrWhiteSpace(filtro.Paciente)) { var nome = filtro.Paciente.Trim().ToLower(); consulta = consulta.Where(a => a.Paciente.ToLower().Contains(nome)); }
        if (!string.IsNullOrWhiteSpace(filtro.Medico)) { var nome = filtro.Medico.Trim().ToLower(); consulta = consulta.Where(a => a.Medico.ToLower().Contains(nome)); }
        var linhas = await consulta.OrderBy(a => a.RegistroLegado || a.ChegadaRegistrada && a.AposAplicacaoRegistrada).ThenByDescending(a => a.DataHora).ThenBy(a => a.Id)
            .Skip(filtro.Pagina * 50).Take(51).ToListAsync(ct);
        var itens = linhas.Take(50).Select(a => new SessaoEnfermagemItem(a.Id, a.PacienteId, a.Paciente,
            a.DataHora, a.Medico, a.Modalidade, a.AtendimentoId, a.ChegadaRegistrada,
            a.AposAplicacaoRegistrada, a.RegistroLegado, a.Concluida, a.PresencaNaoConfirmada)).ToList();
        return new(await ComAvisosAsync(itens, ct), linhas.Count > 50);
    }

    /// <summary>A janela da regra <see cref="RemarcadoPorHorarioNovo"/>: o horário novo nasce até 7 dias depois do antigo.</summary>
    public const int DiasDaRemarcacaoPorHorarioNovo = 7;

    /// <summary>
    /// REMARCADO CRIANDO UM HORÁRIO NOVO (dez/2026): a recepção marcou outro BSV para o mesmo paciente em vez de usar
    /// Remarcar, e o antigo ficou "Agendado". O antigo sai da fila quando: está "Agendado", sem chegada, sem atendimento e
    /// sem registro da enfermagem; e existe outro BSV do mesmo paciente, agendado ou realizado, CRIADO depois da hora do
    /// antigo e até <see cref="DiasDaRemarcacaoPorHorarioNovo"/> dias depois dela, numa data igual ou posterior.
    /// "Criado depois da hora do antigo" é o que separa a remarcação da SÉRIE de sessões: o próximo BSV da série é
    /// marcado antes, e esconder a sessão de quem veio sem a chegada registrada perderia a evolução.
    /// <paramref name="manter"/>: true devolve só os remarcados (a contagem e os testes).
    /// </summary>
    public static IQueryable<Agendamento> Remarcados(ClinicaDbContext db, IQueryable<Agendamento> q, bool manter)
        => manter ? q.Where(RemarcadoPorHorarioNovo(db)) : q.Where(Nao(RemarcadoPorHorarioNovo(db)));

    private static System.Linq.Expressions.Expression<Func<Agendamento, bool>> RemarcadoPorHorarioNovo(ClinicaDbContext db)
        => a => a.Status == StatusAgendamento.Agendado && a.ChegadaEm == null && a.AtendimentoId == null
            && !db.EvolucoesEnfermagem.Any(e => e.AgendamentoId == a.Id && e.CanceladaEm == null)
            && db.Agendamentos.Any(b => b.Id != a.Id && b.PacienteId == a.PacienteId
                && (b.ModalidadePrevista == ModalidadeAtendimento.BsvApenas || b.ModalidadePrevista == ModalidadeAtendimento.BsvComAcupuntura)
                && (b.Status == StatusAgendamento.Agendado || b.Status == StatusAgendamento.Realizado)
                && b.CriadoEm != null && b.CriadoEm > a.DataHora && b.CriadoEm <= a.DataHora.AddDays(DiasDaRemarcacaoPorHorarioNovo)
                && b.DataHora >= a.DataHora);

    private static System.Linq.Expressions.Expression<Func<T, bool>> Nao<T>(System.Linq.Expressions.Expression<Func<T, bool>> e)
        => System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(System.Linq.Expressions.Expression.Not(e.Body), e.Parameters);

    /// <summary>
    /// Os avisos de possível remarcação ou duplicado (<see cref="AvisosDaSessaoEnfermagem"/>) das linhas que faltam
    /// registrar: duas leituras curtas, em fila (mesmo DbContext), só dos pacientes da página.
    /// </summary>
    private async Task<IReadOnlyList<SessaoEnfermagemItem>> ComAvisosAsync(List<SessaoEnfermagemItem> itens, CancellationToken ct)
    {
        var avaliar = itens.Where(AvisosDaSessaoEnfermagem.Avalia).ToList();
        if (avaliar.Count == 0) return itens;
        var pacientes = avaliar.Select(i => i.PacienteId).Distinct().ToList();
        var primeiro = DateOnly.FromDateTime(avaliar.Min(i => i.DataHora));
        var ultimo = DateOnly.FromDateTime(avaliar.Max(i => i.DataHora));
        var inicio = primeiro.ToDateTime(TimeOnly.MinValue);
        var fim = ultimo.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var horarios = await db.Agendamentos.AsNoTracking()
            .Where(a => pacientes.Contains(a.PacienteId) && a.DataHora >= inicio && a.DataHora < fim
                && (a.ModalidadePrevista == ModalidadeAtendimento.BsvApenas || a.ModalidadePrevista == ModalidadeAtendimento.BsvComAcupuntura))
            .Select(a => new AvisosDaSessaoEnfermagem.OutroHorario(a.Id, a.PacienteId, a.DataHora, a.Status)).ToListAsync(ct);
        var de = primeiro.AddDays(-AvisosDaSessaoEnfermagem.DiasDeRemarcacao);
        var ate = ultimo.AddDays(AvisosDaSessaoEnfermagem.DiasDeRemarcacao);
        var evolucoes = await db.EvolucoesEnfermagem.AsNoTracking()
            .Where(e => pacientes.Contains(e.PacienteId) && e.Data >= de && e.Data <= ate && e.CanceladaEm == null)
            .Select(e => new AvisosDaSessaoEnfermagem.EvolucaoDoPaciente(e.PacienteId, e.AgendamentoId, e.Data)).ToListAsync(ct);
        return itens.Select(i => AvisosDaSessaoEnfermagem.Calcular(i, horarios, evolucoes) is { Count: > 0 } avisos ? i with { Avisos = avisos } : i).ToList();
    }
}
