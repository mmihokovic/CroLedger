using CroLedger.Domain;

namespace CroLedger.Application;

public sealed record PayrollPersonInput(Guid Id, string Name, string Oib, string Address, string MunicipalityCode, string Iban,
    InsuranceBasis Basis, DateOnly From, DateOnly? To, bool SecondPillar, string InsuranceEvidence);
public sealed record PayrollPersonView(PayrollPersonInput Profile, string UpdatedBy);

public sealed record PayrollLineInput(Guid PersonId, decimal Gross, decimal WorkFraction, decimal Hours, decimal Allowance,
    decimal LowerRate, decimal UpperRate, decimal TotalMonthlyGross, string TaxEvidence, string RecipientCode,
    string IncomeCode, decimal? ReviewedDirectorBase = null, string? DirectorBaseEvidence = null);
public sealed record PayrollAccounts(string Wages, string EmployerCost, string NetPayable, string IncomeTax,
    string PensionOne, string PensionTwo, string Health);
public sealed record PayrollRunInput(Guid Id, int Year, int Month, DateOnly BookedOn, string Reference,
    IReadOnlyList<PayrollLineInput> Lines, PayrollAccounts Accounts);
public sealed record PayrollSlip(PayrollPersonInput Person, PayrollLineInput Input, WageAmounts Amounts);
public sealed record PayrollDocument(int Year, int Month, DateOnly BookedOn, DateOnly LatestPayday, string Reference,
    string EmployerName, string EmployerOib, string EmployerAddress, IReadOnlyList<PayrollSlip> Payslips);
public sealed record PayrollRunView(Guid Id, PayrollDocument Document, Guid JournalId, Guid? ReversalId,
    DateOnly? FiledOn, string? FilingReference, string PostedBy);
public sealed record PayrollFilingInput(DateOnly FiledOn, string Reference);
