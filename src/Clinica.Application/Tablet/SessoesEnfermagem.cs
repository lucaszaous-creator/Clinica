using Clinica.Domain;
using Clinica.Domain.Entities;

namespace Clinica.Application.Tablet;

/// <summary>
/// A fila da enfermagem (BSV e BSV + acupuntura) vista de fora da Infrastructure (out/2026):
/// a tela Blazor do Consultório e o portal do tablet leem pela mesma interface, e quem consulta
/// o banco continua sendo o <c>SessoesEnfermagemService</c>.
/// </summary>
public interface ISessoesEnfermagem
{
    Task<SessoesEnfermagemPagina> ListarAsync(int usuarioId, FiltroSessoesEnfermagem filtro, DateOnly hoje, CancellationToken ct = default);
}

public sealed record FiltroSessoesEnfermagem(string? Paciente = null, DateOnly? Inicio = null,
    DateOnly? Fim = null, string? Medico = null, string Situacao = "Hoje", int Pagina = 0);
public sealed record SessaoEnfermagemItem(int Id, int PacienteId, string Paciente, DateTime DataHora,
    string Medico, ModalidadeAtendimento Modalidade, int? AtendimentoId, bool ChegadaRegistrada,
    bool AposAplicacaoRegistrada, bool RegistroLegado, bool Concluida,
    bool PresencaNaoConfirmada = false, IReadOnlyList<string>? Avisos = null)
{
    /// <summary>
    /// PRESENÇA NÃO CONFIRMADA (dez/2026, decisão do dono): horário de dia anterior a hoje ainda "Agendado", sem chegada
    /// registrada pela recepção. A enfermeira evolui dias depois, e o paciente pode ter vindo sem a recepção registrar a
    /// chegada — por isso a linha FICA na fila, com esta etiqueta, e o horário aparece na conciliação da agenda da
    /// recepção (confirmar presença, Faltou, Cancelar, Remarcar). Nada sai da fila por tempo: só por ação da recepção
    /// (ver <c>SessoesEnfermagemService</c>).
    /// </summary>
    public string? Etiqueta => PresencaNaoConfirmada ? "Presença não confirmada pela recepção" : null;
    public bool Registrada => RegistroLegado || ChegadaRegistrada && AposAplicacaoRegistrada;
    public string ModalidadeTexto => Modalidade == ModalidadeAtendimento.BsvApenas ? "BSV" : "BSV + acupuntura";
    public string Situacao => RegistroLegado ? "Registro anterior às fases — conferir no prontuário"
        : Registrada ? "Chegada e após aplicação registrados"
        : ChegadaRegistrada ? "Chegada registrada · após aplicação pendente"
        : AposAplicacaoRegistrada ? "Após aplicação registrada · chegada pendente"
        : "Chegada e após aplicação pendentes";
    public string Atendimento => Concluida ? "Concluído — permite registro tardio" : "Aberto";
}
public sealed record SessoesEnfermagemPagina(IReadOnlyList<SessaoEnfermagemItem> Itens, bool Mais);


/// <summary>O que a tela de Sessões de enfermagem AFIRMA: as situações do filtro, o tom do selo e o rodapé da página.</summary>
public static class SessoesEnfermagemNaTela
{
    public const string SituacaoPadrao = "DiaEPendentes";

    /// <summary>
    /// O CORTE DAS PENDÊNCIAS (dez/2026, decisão do dono): a fila de pendentes ("Pendentes" e a parte anterior a hoje de
    /// "Hoje e pendentes anteriores") só traz horários deste dia em diante. O que é anterior não some do sistema, não é
    /// apagado nem ganha evolução: continua em "Todas no período" e "Evoluções registradas". Um lugar só, com teste.
    /// </summary>
    public static readonly DateOnly PendenciasDesde = new(2026, 10, 10);

    /// <summary>Os códigos são os que o serviço aceita; o nome é o que a tela mostra.</summary>
    public static readonly IReadOnlyList<(string Codigo, string Nome)> Situacoes =
    [
        ("DiaEPendentes", "Hoje e pendentes anteriores"),
        ("Hoje", "Sessões de hoje"),
        ("Pendentes", "Evoluções pendentes"),
        ("Registradas", "Evoluções registradas"),
        ("Todas", "Todas no período"),
    ];

    /// <summary>Registrada é sucesso; o registro anterior às fases pede conferência; o resto falta.</summary>
    public static string Tom(SessaoEnfermagemItem s)
        => s.RegistroLegado ? "info" : s.Registrada ? "sucesso" : "aviso";

    /// <summary>"Página 2 · 50 sessões · há mais" — a página cheia diz que existe a seguinte.</summary>
    public static string Resumo(int pagina, int quantidade, bool mais)
        => $"Página {pagina + 1} · {quantidade} sessão(ões){(mais ? " · há mais na próxima página" : "")}";
}

/// <summary>
/// O AVISO DE POSSÍVEL REMARCAÇÃO OU DUPLICADO na linha pendente (dez/2026). Dois sinais, para a enfermeira decidir rápido sem abrir a ficha: outro horário de
/// BSV do mesmo paciente no mesmo dia (cancelado ou não) e evolução de enfermagem registrada noutra sessão a até
/// <see cref="DiasDeRemarcacao"/> dias. Só AVISA: não tira nada da fila — quem corrige o horário (e o atendimento, que
/// afeta o faturamento) é a recepção.
/// </summary>
public static class AvisosDaSessaoEnfermagem
{
    public const int DiasDeRemarcacao = 4;

    /// <summary>Outro horário de BSV do mesmo paciente.</summary>
    public sealed record OutroHorario(int Id, int PacienteId, DateTime DataHora, StatusAgendamento Status);

    /// <summary>Uma evolução de enfermagem válida do paciente (<paramref name="AgendamentoId"/> nulo = fora de sessão).</summary>
    public sealed record EvolucaoDoPaciente(int PacienteId, int? AgendamentoId, DateOnly Data);

    /// <summary>Só a linha que ainda falta registrar.</summary>
    public static bool Avalia(SessaoEnfermagemItem s) => !s.Registrada;

    public static IReadOnlyList<string> Calcular(SessaoEnfermagemItem s, IEnumerable<OutroHorario> horarios, IEnumerable<EvolucaoDoPaciente> evolucoes)
    {
        if (!Avalia(s)) return [];
        var avisos = new List<string>();
        var dia = DateOnly.FromDateTime(s.DataHora);
        foreach (var h in horarios.Where(h => h.PacienteId == s.PacienteId && h.Id != s.Id && DateOnly.FromDateTime(h.DataHora) == dia)
                     .OrderBy(h => h.DataHora).ThenBy(h => h.Id))
            avisos.Add($"Outro BSV no mesmo dia: {h.DataHora:HH\\:mm} ({Rotulo(h.Status)})");
        var datas = evolucoes
            .Where(e => e.PacienteId == s.PacienteId && e.AgendamentoId != s.Id && Math.Abs(e.Data.DayNumber - dia.DayNumber) <= DiasDeRemarcacao)
            .Select(e => e.Data).Distinct()
            .OrderBy(d => Math.Abs(d.DayNumber - dia.DayNumber)).ThenBy(d => d).Take(2).Order().ToList();
        if (datas.Count > 0)
            avisos.Add("Possível remarcação: evoluído em " + string.Join(" e ", datas.Select(d => d.ToString("dd/MM", System.Globalization.CultureInfo.InvariantCulture))));
        return avisos;
    }

    private static string Rotulo(StatusAgendamento s) => s switch
    {
        StatusAgendamento.Agendado => "agendado",
        StatusAgendamento.Realizado => "realizado",
        StatusAgendamento.Cancelado => "cancelado",
        StatusAgendamento.Faltou => "faltou",
        StatusAgendamento.Substituido => "lançado por fora",
        _ => s.ToString().ToLowerInvariant()
    };
}
