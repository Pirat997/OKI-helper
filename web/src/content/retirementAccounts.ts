// Single source of text for the account guide on /compare#guide.
// Limits and rates are never written here: use {token} placeholders, filled from the API `assumptions`
// (tokens: taxYear, ikeLimit, ikzeLimit, okiLimit, okiTaxRate, pitAllowance, pitThreshold, pitLowerRate,
// pitUpperRate, pitLinearRate, belkaRate, ikzeExitRate). Mark anything legally uncertain with "verify".

export type GuideAccountId = 'IKE' | 'IKZE' | 'OKI'

export interface GuideAccount {
  id: GuideAccountId
  name: string
  provisional: boolean
  definition: string
  benefits: string[]
  limitations: string[]
  qualification: string[]
  earlyWithdrawal: string[]
  partialWithdrawals: string
  transfers: string
  inheritance: string
  typicalInvestor: string
}

export interface GlossaryEntry { id: string; term: string; definition: string }

export const guideTitle = 'Account guide: IKE, IKZE and OKI'
export const guideIntro =
  'A short, plain-language overview of the three Polish tax-advantaged retirement wrappers. Limits and rates in this guide come from the same tax configuration as the comparison (run a comparison to fill them in); legal details can change, so verify them with the official sources or your provider before acting.'

export const guideAccounts: GuideAccount[] = [
  {
    id: 'IKE',
    name: 'IKE (Individual Retirement Account)',
    provisional: false,
    definition:
      'A long-term savings and investment account in which the gains are not subject to the capital gains (Belka) tax if the withdrawal meets the qualification rules.',
    benefits: [
      'Qualified withdrawals are free of the {belkaRate} Belka tax on gains.',
      'Money can be invested in stocks, ETFs, bonds and funds offered by the provider.',
      'No tax deduction is needed at deposit time, so the account is simple to use.',
    ],
    limitations: [
      'Yearly deposit limit for {taxYear}: {ikeLimit} (verify the limit for the year you pay in).',
      'One IKE per person (verify whether it can be held at one provider only).',
      'Deposits do not reduce your income tax.',
    ],
    qualification: [
      'A tax-free withdrawal normally requires age 60 (or age 55 in qualifying pension cases) and contributions in at least five calendar years; statutory alternatives and details may apply, so verify the current rules.',
    ],
    earlyWithdrawal: [
      'A withdrawal that does not meet the qualification rules is treated as a return of the account: the gains are taxed with the {belkaRate} Belka tax (verify the exact treatment).',
    ],
    partialWithdrawals:
      'Partial withdrawals are allowed. Qualified partial withdrawals are tax-free; an unqualified partial withdrawal can trigger Belka tax on the gains it contains (verify).',
    transfers:
      'The account can be moved to another provider without closing it; the tax status and the qualification history are kept (verify the procedure and fees with both providers).',
    inheritance:
      'You can name beneficiaries. They may take over or withdraw the balance, but the tax result can differ from a qualified withdrawal (verify).',
    typicalInvestor:
      'A saver who wants tax-free long-term growth, expects to keep the money until retirement and cannot or does not want to use the IKZE deduction, or has already used the IKZE limit.',
  },
  {
    id: 'IKZE',
    name: 'IKZE (Individual Retirement Security Account)',
    provisional: false,
    definition:
      'A retirement account in which deposits reduce your income tax in the year you pay them in (the IKZE refund), and a qualified withdrawal is taxed at a low flat exit rate.',
    benefits: [
      'Each deposit lowers your income tax. On the PIT scale the refund is your marginal rate ({pitLowerRate} up to {pitThreshold} of income, {pitUpperRate} above it), on linear tax it is {pitLinearRate} of the deposit.',
      'A qualified withdrawal is taxed at only {ikzeExitRate}.',
      'The refund can be reinvested, which raises long-term wealth.',
    ],
    limitations: [
      'Yearly deposit limit for {taxYear} for your employment type: {ikzeLimit}. The limit is higher for self-employed people (verify).',
      'One IKZE per person.',
      'Only income taxed under the PIT scale or linear tax benefits from the deduction; verify how other income types are treated.',
    ],
    qualification: [
      'A qualified withdrawal generally requires age 65 and contributions in at least five calendar years; verify the current requirements.',
    ],
    earlyWithdrawal: [
      'An early withdrawal loses the qualified flat {ikzeExitRate} rate and is taxed under the PIT scale. For a linear-taxed self-employed person, the comparison models this separately from business income; verify the current treatment.',
      'The higher exit tax can cancel much of the earlier refund, so IKZE rarely pays off for money you may need soon.',
    ],
    partialWithdrawals:
      'Partial withdrawals are generally not available; an unqualified withdrawal is normally a full withdrawal and is taxed as described above. Verify current rules.',
    transfers:
      'IKZE can be transferred to another provider without a tax event (verify the procedure and fees).',
    inheritance:
      'You can name beneficiaries who can withdraw the balance; the tax rate for them differs from a qualified withdrawal by the owner (verify).',
    typicalInvestor:
      'A person with a meaningful income tax bill, especially in the higher PIT bracket or a self-employed person on linear tax, who can leave the money untouched until retirement.',
  },
  {
    id: 'OKI',
    name: 'OKI (Osobiste Konto Inwestycyjne) — provisional',
    provisional: true,
    definition:
      'A planned personal investment account that is expected to start in 2027. All rules below are provisional and not legally confirmed — verify them against the final law before relying on them.',
    benefits: [
      'Gains are expected to be taxed through a small yearly asset tax on the balance above an exemption instead of the Belka tax at withdrawal (verify).',
      'No yearly deposit cap in the model; the balance above {okiLimit} is subject to the asset tax of {okiTaxRate} per year (verify).',
      'Expected to be more flexible for early access than IKE and IKZE (verify).',
    ],
    limitations: [
      'The asset tax of {okiTaxRate} applies to the part of the balance above {okiLimit} (verify the base and the rate).',
      'Final eligibility rules, provider availability and allowed instruments are not confirmed — verify.',
    ],
    qualification: [
      'Qualification rules for OKI are not final. The comparison assumes the account can be used before retirement without an extra exit tax — verify.',
    ],
    earlyWithdrawal: [
      'The model assumes no extra exit tax for OKI; this is an assumption, not a confirmed legal rule — verify.',
    ],
    partialWithdrawals:
      'Not confirmed. Check the final rules for partial withdrawals before you plan around them (verify).',
    transfers: 'Not confirmed. Check whether transfers between providers will be supported (verify).',
    inheritance: 'Not confirmed. Check how the account will be treated in inheritance (verify).',
    typicalInvestor:
      'An investor who wants tax-light investing with flexible access, who has used or cannot use IKE and IKZE, or who plans to invest more than their limits allow.',
  },
]

export const glossary: GlossaryEntry[] = [
  {
    id: 'belka',
    term: 'Belka tax',
    definition:
      'The tax on capital gains in a normal (taxable) account, {belkaRate} of the profit. IKE and IKZE aim to avoid or reduce it.',
  },
  {
    id: 'pit',
    term: 'PIT scale',
    definition:
      'Progressive income tax: {pitLowerRate} on income up to {pitThreshold}, {pitUpperRate} above it, with a tax-free allowance of {pitAllowance} (as configured for {taxYear}; verify).',
  },
  {
    id: 'linear',
    term: 'Linear tax',
    definition: 'A flat income tax of {pitLinearRate} that some self-employed people choose instead of the PIT scale.',
  },
  {
    id: 'refund',
    term: 'IKZE refund',
    definition:
      'The reduction of your income tax for the year in which you pay into IKZE. It is your marginal tax rate (or the linear rate) times the deposit. The comparison reinvests it in a taxable account.',
  },
  {
    id: 'qualified',
    term: 'Qualified withdrawal',
    definition:
      'A withdrawal that meets the age and paying-in rules of the account, so it gets the favourable tax treatment (verify the current rules).',
  },
  {
    id: 'oki-tax',
    term: 'OKI asset tax',
    definition:
      'A provisional yearly tax of {okiTaxRate} on the OKI balance above {okiLimit}. It replaces tax on gains (verify; not legally confirmed).',
  },
  {
    id: 'effective-return',
    term: 'Effective return',
    definition:
      'The annualised return you actually earn on your own money after all taxes and refunds, measured with an IRR over the yearly contributions and the final net value.',
  },
]
