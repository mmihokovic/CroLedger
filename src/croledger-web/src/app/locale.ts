import { DOCUMENT } from '@angular/common';
import { Injectable, effect, inject, signal } from '@angular/core';
import type { Currency, Language } from './api';
import { companyEn, companyHr } from './company-messages';
import { operationsEn, operationsHr } from './company-operations-messages';
import { flatRateEn, flatRateHr } from './flat-rate-tax-messages';
import { advanceEn, advanceHr } from './flat-rate-advance-messages';
import { kprEn, kprHr } from './kpr-messages';
import { revolutEn, revolutHr } from './revolut-messages';
import { gbpEn, gbpHr } from './gbp-payment-messages';
import { contributionEn, contributionHr } from './flat-rate-contribution-messages';
import { calendarEn, calendarHr } from './flat-rate-tax-calendar-messages';
import { settlementEn, settlementHr } from './posd-settlement-messages';

import { conversionEn, conversionHr } from './conversion-messages';
import { handoverEn, handoverHr } from './handover-messages';
import { transitionEn, transitionHr } from './transition-messages';
import { limitsEn, limitsHr } from './limits-messages';
import { transferEn, transferHr } from './transfer-messages';
import { importEn, importHr } from './import-messages';
import { domesticEn, domesticHr } from './domestic-messages';
import { closeEn, closeHr } from './close-messages';
import { tradeEn, tradeHr } from './trade-messages';

const en = {
  ...tradeEn,
  ...closeEn,
  ...importEn, ...transferEn,
  ...limitsEn,
  ...transitionEn,
  ...handoverEn, ...conversionEn,
  ...domesticEn,
  ...companyEn,
  ...operationsEn,
  ...flatRateEn,
  ...advanceEn,
  ...kprEn,
  ...revolutEn,
  ...gbpEn,
  ...contributionEn,
  ...calendarEn,
  ...settlementEn,
  setupTrade: 'Set up your business',
  setupBusiness: 'Enter business details, VAT status, payment instructions and invoice numbering.',
  setupTax: 'Check the dates, tax regime, insurance and VAT status. Review the periods before saving.',
  setupFirst: '1/2 · Business details',
  setupSecond: '2/2 · Tax profile',
  setupResume: 'Save this step to continue later from the dashboard.',
  setupReview: 'Review periods',
  dashboard: 'Overview', invoices: 'Invoices', customers: 'Customers', receipts: 'Turnover book (KPR)', settings: 'Settings',
  skip: 'Skip to content', menu: 'Main navigation', logout: 'Sign out', login: 'Sign in', setup: 'Set up CroLedger',
  loginNote: 'Leave the username empty to sign in as the administrator.',
  setupNote: 'You are creating the administrator account for this installation. Enter the one-time code from the setup-code file in the server state folder.',
  setupPasswordHint: 'Your password protects access to business records. Use 14 to 128 characters, for example several unrelated words. Save it for future sign-ins.',
  setupRemaining: 'Characters still needed',
  setupCode: 'Setup code', password: 'Administrator password', demo: 'Demo · Fictitious data',
  demoNote: 'Demo documents carry a watermark and fictitious banking details.',
  loading: 'Loading…', retry: 'Try again', save: 'Save', cancel: 'Cancel', saved: 'Saved', back: 'Back to invoices',
  newInvoice: 'New invoice', demoEu: 'Create EU demo draft', demoNonEu: 'Create non-EU demo draft', edit: 'Edit', open: 'Open',
  search: 'Search', searchInvoices: 'Customer or invoice number', searchCustomers: 'Customer, country or identifier',
  allStatuses: 'All statuses', status: 'Status', currency: 'Currency', invoiceLanguage: 'Invoice language',
  noInvoices: 'No invoices found.', noCustomers: 'No customers found.', noPayments: 'No receipts recorded.',
  number: 'Invoice number', customer: 'Customer', total: 'Total', paidAmount: 'Paid amount', due: 'Due date',
  issueDate: 'Issue date', serviceDate: 'Service date', paymentTerms: 'Payment terms (days)', previous: 'Previous', next: 'Next',
  draft: 'Draft', issued: 'Issued', credited: 'Credited', creditNote: 'Credit note',
  unpaid: 'Unpaid', partiallyPaid: 'Partially paid', paid: 'Paid',
  outstanding: 'Outstanding by currency', noOutstanding: 'There are no outstanding invoices.',
  recentPayments: 'Recent receipts', amount: 'Amount received', receivedOn: 'Date received', euroAmount: 'EUR amount',
  invoice: 'Invoice', chooseCustomer: 'Choose a customer', profileRequired: 'Complete your taxpayer profile in Settings before issuing.',
  updateDraft: 'Edit draft', saveDraft: 'Save draft', lineItems: 'Invoice items', addLine: 'Add item', removeLine: 'Remove item',
  description: 'Description', quantity: 'Quantity', unit: 'Unit', unitPrice: 'Unit price', discountPercent: 'Discount (%)',
  vatScope: 'Croatian VAT scope', withinScope: 'Within scope (including exempt supplies)', outsideScope: 'Outside scope',
  unknown: 'Unconfirmed', countryFormat: 'Two-letter country code', serviceRecipientCountry: 'Country of receiving establishment',
  placeOfSupply: 'Place of supply',
  classifyService: 'I confirm these services follow the general B2B place-of-supply rule under Article 17(1).',
  vatTreatment: 'Cross-border VAT treatment', euReverseCharge: 'EU VAT territory · Reverse charge',
  nonEu: 'Outside EU VAT territory · Supplier charges no tax',
  nonEuReverseCharge: 'Outside EU VAT territory · Reverse charge',
  euVatHelp: 'Use the supplier’s assigned Croatian VAT ID and the receiving business’s VAT ID. Verify their status in VIES.',
  legalNote: 'Tax treatment note', legalHelp: 'Enter the applicable wording for this transaction. Required for supplies outside the EU VAT territory.',
  invoiceConversion: 'EUR equivalent at issuance', invoiceConversionHelp: 'Enter the applicable rate, date and source for the EUR total on this invoice.',
  invoiceRate: 'Invoice exchange rate (EUR per unit)', invoiceRateSource: 'Invoice exchange rate source', euroEquivalent: 'EUR equivalent',
  creditConversionHelp: 'Enter the applicable rate, date and source for the original invoice.',
  bankTransfer: 'Payment method · Bank transfer', draftPdf: 'Download draft PDF', pdf: 'Download PDF', csv: 'Export CSV',
  issue: 'Issue invoice', duplicate: 'Duplicate draft', repeat: 'Draft for next month',
  subtotal: 'Subtotal', discounts: 'Discount',
  credit: 'Issue full credit', creditReason: 'Reason for credit', relatedInvoice: 'Open related document',
  creditHelp: 'A full credit creates a separate document and closes this unpaid invoice.',
  payment: 'Record bank receipt', bankReference: 'Bank transaction reference', rate: 'EUR per unit of invoice currency',
  rateDate: 'Rate effective date', rateEvidence: 'Rate source and reason for manual entry', classification: 'Receipt treatment',
  chooseTreatment: 'Confirm receipt treatment', turnover: 'Include in tracked turnover', excluded: 'Exclude from tracked turnover',
  exclusionReason: 'Reason for exclusion', paymentHistory: 'Receipt history',
  newCustomer: 'New customer', editCustomer: 'Edit customer', name: 'Business name', address: 'Postal address',
  billingCountry: 'Billing country', taxCountry: 'Tax establishment country', kind: 'Customer type',
  business: 'Business', consumer: 'Consumer', businessIdentifier: 'Business identifier', vatIdentifier: 'VAT identifier',
  taxpayer: 'Taxpayer profile', oib: 'OIB', vatStatus: 'VAT register status',
  supplierVatIdentifier: 'Assigned Croatian VAT ID', supplierVatHelp: 'Enter HR followed by your OIB if Porezna has assigned you an EU VAT ID.',
  outsideRegister: 'Outside VAT register', registered: 'Registered for VAT', email: 'Contact email',
  iban: 'IBAN', bic: 'SWIFT/BIC', series: 'Invoice series', firstNumber: 'First number for a new year and series',
  threshold: 'Personal annual reminder (EUR)', year: 'Year', trackedTurnover: 'Recorded turnover',
  thresholdUnset: 'Threshold not configured', apply: 'Apply',
  ordinary: 'Eligible for the supported ordinary invoice flow.',
  needsClassification: 'Confirm the buyer type, tax establishment, receiving establishment, general B2B rule and VAT treatment.',
  consumerUnsupported: 'Consumer invoicing requires the separate F1 workflow. This draft cannot be issued here.',
  domesticUnsupported: 'This domestic transaction is outside the current issuance workflow. Open Domestic invoices and fiscalisation.',
  unsupportedInvoice: 'This workflow issues general-rule cross-border business services outside Croatian VAT scope.',
  reviewVatTerritory: 'The receiving establishment and VAT treatment require review. Check the actual VAT territory.',
  taxpayerRequired: 'Add a taxpayer profile in Settings.',
  staleInvoice: 'The draft has changed. Reopen it before making further changes.',
  immutableInvoice: 'Issued documents are locked. Use a credit document to correct an eligible invoice.',
  invalidCsrf: 'The session token has refreshed. Try the action again.',
  unexpectedError: 'The operation failed. Try again.',
  invalidRequest: 'Check the form values and try again.',
  wrongPassword: 'The username or password was incorrect.', wrongSetupCode: 'The setup code was incorrect.',
  alreadySetUp: 'An administrator already exists. Reload to sign in.',
  passwordLength: 'Enter 14 to 128 characters.', rateLimited: 'Too many attempts. Try again in a minute.',
  rateRequired: 'Enter an exchange rate, its effective date and evidence.',
  rateDateInvalid: 'The rate date must be on or before the receipt date.',
  overpayment: 'The receipt exceeds the outstanding amount.',
  duplicateReference: 'This invoice already has a receipt with that bank reference.',
  legalNoteRequired: 'Enter a tax treatment note before issuing.',
  missingBusinessIdentifier: 'Record a business identifier or VAT identifier for this customer.',
  supplierVatId: 'Enter your assigned Croatian VAT ID in the format HR followed by your OIB.',
  supplierVatIdRequired: 'Add your assigned Croatian VAT ID in Settings before issuing EU reverse-charge invoices.',
  customerEuVatIdRequired: 'Add the receiving business’s valid EU VAT ID in Customers and check its VAT jurisdiction.',
  invoiceRateRequired: 'Enter the invoice exchange rate, its effective date and its source for the EUR equivalent.',
  invoiceRateInvalid: 'Enter a positive invoice rate with up to eight decimal places and a valid effective date.',
  invoiceRateDate: 'The invoice rate must be effective on or before the invoice date.',
  positiveTotal: 'The invoice total must be positive.',
  lineAmounts: 'Check quantities, prices and discounts. Use up to four decimal places for quantity and price and two for percentage.',
  lineCount: 'Add between 1 and 100 items.',
  receiptAmounts: 'Enter a positive amount with up to two decimals and a rate with up to eight.',
  receivedOnInvalid: 'Choose a receipt date from the issue date through today.',
  serviceDateInvalid: 'Enter a completed service date on or before issue.',
  invoiceNext: 'Expected invoice number',
  invoiceCheck: 'The number is assigned on issue. Check the sequence, customer, tax note, exchange rate and payment details in the draft PDF.',
  invoiceNumberChanged: 'Another number is now next. Reload the draft and verify the new number before issuing.',
  previewEdited: 'Next number with unsaved settings',
  previewSaved: 'Next number with saved settings',
  previewTaken: 'This number is already in use. Check the sequence before issuing.',
  previewFailed: 'Preview unavailable. Check the draft before issuing.',
  previewHelp: 'For cross-border B2B invoices. Preview does not reserve a number. The series is an internal code. An existing counter overrides the starting number.',
  previewImport: 'Import historical invoices instead',
  continueSave: 'To continue an existing sequence without importing, save these settings first.',
  continueTitle: 'Continue without import',
  continueGuide: 'Use only for an unused series. Enter the last number issued outside CroLedger. This fixes the counter for the year without creating old invoices or receipts.',
  continueLast: 'Last invoice number',
  continueConfirm: 'I verified the year, series and next number. I understand this cannot be reset here.',
  continueInvalid: 'Use a number such as 23-1-1, below 999999.',
  continuationConflict: 'Sequence unavailable. Reload settings and check the year, existing numbers and series.',
  numberLimit: 'The numbering range for this year and series is exhausted.',
  invoiceNotFound: 'The invoice was not found.', customerNotFound: 'The customer was not found.',
  creditUnavailable: 'Only an unpaid issued invoice can be fully credited in this version.',
  fixedTaxpayer: 'Use a separate installation for a different OIB or legal form once the business is active.',
  oibInvalid: 'Enter a valid Croatian OIB.', ibanInvalid: 'Enter a valid Croatian IBAN.', bicInvalid: 'Enter a Croatian SWIFT/BIC.',
  thresholdAmount: 'Enter a positive threshold with up to two decimal places.',
  taxCountryInvalid: 'Enter a valid two-letter country code.', seriesInvalid: 'Use up to 12 letters or digits and a first number between 1 and 999999.',
  demoProfile: 'The demo uses a fixed synthetic taxpayer.',
} as const;

export type Message = keyof typeof en;

const hr: Record<Message, string> = {
  ...tradeHr,
  ...closeHr,
  ...importHr, ...transferHr,
  ...limitsHr,
  ...transitionHr,
  ...handoverHr, ...conversionHr,
  ...domesticHr,
  ...companyHr,
  ...operationsHr,
  ...flatRateHr,
  ...advanceHr,
  ...kprHr,
  ...revolutHr,
  ...gbpHr,
  ...contributionHr,
  ...calendarHr,
  ...settlementHr,
  setupTrade: 'Postavljanje obrta',
  setupBusiness: 'Unesite podatke obrta, status PDV-a, upute za plaćanje i numeraciju računa.',
  setupTax: 'Provjerite datume, način oporezivanja, osnovu osiguranja i status PDV-a. Prije spremanja pregledajte razdoblja.',
  setupFirst: '1/2 · Podaci obrta',
  setupSecond: '2/2 · Porezni profil',
  setupResume: 'Spremite ovaj korak kako biste kasnije mogli nastaviti s pregleda.',
  setupReview: 'Pregled razdoblja',
  dashboard: 'Pregled', invoices: 'Računi', customers: 'Kupci', receipts: 'Knjiga prometa (KPR)', settings: 'Postavke',
  skip: 'Preskoči na sadržaj', menu: 'Glavna navigacija', logout: 'Odjava', login: 'Prijava', setup: 'Postavite CroLedger',
  loginNote: 'Ostavite korisničko ime prazno za prijavu administratora.',
  setupNote: 'Ovdje stvarate administratorski račun za ovu instalaciju. Jednokratni kod pronaći ćete u datoteci setup-code u mapi stanja poslužitelja.',
  setupPasswordHint: 'Lozinka štiti pristup poslovnim podacima. Odaberite 14 do 128 znakova, primjerice nekoliko nepovezanih riječi. Sačuvajte je za buduće prijave.',
  setupRemaining: 'Broj znakova koji još nedostaju',
  setupCode: 'Kod za postavljanje', password: 'Administratorska lozinka', demo: 'Demo · Izmišljeni podaci',
  demoNote: 'Demo dokumenti imaju oznaku i izmišljene podatke za uplatu.',
  loading: 'Učitavanje…', retry: 'Pokušaj ponovno', save: 'Spremi', cancel: 'Odustani', saved: 'Spremljeno', back: 'Natrag na račune',
  newInvoice: 'Novi račun', demoEu: 'Izradi demo nacrt za EU', demoNonEu: 'Izradi demo nacrt izvan EU-a', edit: 'Uredi', open: 'Otvori',
  search: 'Pretraži', searchInvoices: 'Kupac ili broj računa', searchCustomers: 'Kupac, država ili identifikator',
  allStatuses: 'Svi statusi', status: 'Status', currency: 'Valuta', invoiceLanguage: 'Jezik računa',
  noInvoices: 'Nema računa koji odgovaraju pretrazi.', noCustomers: 'Nema kupaca koji odgovaraju pretrazi.', noPayments: 'Nema evidentiranih primitaka.',
  number: 'Broj računa', customer: 'Kupac', total: 'Ukupno', paidAmount: 'Uplaćeno', due: 'Datum dospijeća',
  issueDate: 'Datum izdavanja', serviceDate: 'Datum usluge', paymentTerms: 'Rok plaćanja (dani)', previous: 'Prethodna', next: 'Sljedeća',
  draft: 'Nacrt', issued: 'Izdan', credited: 'Odobren', creditNote: 'Knjižno odobrenje',
  unpaid: 'Neplaćen', partiallyPaid: 'Djelomično plaćen', paid: 'Plaćen',
  outstanding: 'Otvorena potraživanja po valuti', noOutstanding: 'Nema otvorenih potraživanja.',
  recentPayments: 'Posljednji primici', amount: 'Primljeni iznos', receivedOn: 'Datum primitka', euroAmount: 'Iznos u EUR',
  invoice: 'Račun', chooseCustomer: 'Odaberite kupca', profileRequired: 'Prije izdavanja dovršite profil poreznog obveznika u postavkama.',
  updateDraft: 'Uredi nacrt', saveDraft: 'Spremi nacrt', lineItems: 'Stavke računa', addLine: 'Dodaj stavku', removeLine: 'Ukloni stavku',
  description: 'Opis', quantity: 'Količina', unit: 'Jedinica', unitPrice: 'Jedinična cijena', discountPercent: 'Popust (%)',
  vatScope: 'Područje hrvatskog PDV-a', withinScope: 'U području primjene (uključujući oslobođene isporuke)',
  outsideScope: 'Izvan područja primjene', unknown: 'Nepotvrđeno', countryFormat: 'Dvoslovna oznaka države',
  serviceRecipientCountry: 'Država poslovnog nastana koji prima uslugu',
  placeOfSupply: 'Mjesto obavljanja usluge',
  classifyService: 'Potvrđujem da se na ove usluge primjenjuje opće B2B pravilo o mjestu obavljanja iz čl. 17. st. 1.',
  vatTreatment: 'PDV tretman prekogranične usluge', euReverseCharge: 'Područje PDV-a EU-a · Prijenos porezne obveze',
  nonEu: 'Izvan područja PDV-a EU-a · Izdavatelj ne obračunava porez',
  nonEuReverseCharge: 'Izvan područja PDV-a EU-a · Prijenos porezne obveze',
  euVatHelp: 'Upotrijebite dodijeljeni hrvatski PDV ID i PDV ID poslovnog primatelja. Provjerite valjanost u VIES-u.',
  legalNote: 'Porezna napomena', legalHelp: 'Unesite tekst primjenjiv na transakciju. Obvezno za isporuke izvan područja PDV-a EU-a.',
  invoiceConversion: 'Protuvrijednost u EUR pri izdavanju', invoiceConversionHelp: 'Unesite primjenjivi tečaj, datum i izvor za ukupan iznos računa u EUR.',
  invoiceRate: 'Tečaj računa (EUR po jedinici)', invoiceRateSource: 'Izvor tečaja računa', euroEquivalent: 'Protuvrijednost u EUR',
  creditConversionHelp: 'Unesite primjenjivi tečaj, datum i izvor za izvorni račun.',
  bankTransfer: 'Način plaćanja · Bankovna uplata', draftPdf: 'Preuzmi PDF nacrta', pdf: 'Preuzmi PDF', csv: 'Izvezi CSV',
  issue: 'Izdaj račun', duplicate: 'Dupliciraj u nacrt', repeat: 'Nacrt za sljedeći mjesec',
  subtotal: 'Međuzbroj', discounts: 'Popust',
  credit: 'Izdaj potpuno odobrenje', creditReason: 'Razlog odobrenja', relatedInvoice: 'Otvori povezani dokument',
  creditHelp: 'Potpunim odobrenjem nastaje zaseban dokument i zatvara se ovaj neplaćeni račun.',
  payment: 'Evidentiraj bankovni primitak', bankReference: 'Referenca bankovne transakcije', rate: 'EUR po jedinici valute računa',
  rateDate: 'Datum primjene tečaja', rateEvidence: 'Izvor tečaja i razlog ručnog unosa', classification: 'Vrsta primitka',
  chooseTreatment: 'Potvrdite vrstu primitka', turnover: 'Uključi u evidentirani promet', excluded: 'Isključi iz evidentiranog prometa',
  exclusionReason: 'Razlog isključenja', paymentHistory: 'Povijest primitaka',
  newCustomer: 'Novi kupac', editCustomer: 'Uredi kupca', name: 'Naziv poslovnog subjekta', address: 'Poštanska adresa',
  billingCountry: 'Država adrese računa', taxCountry: 'Država poreznog sjedišta', kind: 'Vrsta kupca',
  business: 'Poslovni subjekt', consumer: 'Potrošač', businessIdentifier: 'Poslovni identifikator', vatIdentifier: 'PDV identifikator',
  taxpayer: 'Profil poreznog obveznika', oib: 'OIB', vatStatus: 'Status u registru PDV-a',
  supplierVatIdentifier: 'Dodijeljeni hrvatski PDV ID', supplierVatHelp: 'Unesite HR i svoj OIB ako vam je Porezna uprava dodijelila PDV ID za EU.',
  outsideRegister: 'Izvan registra PDV-a', registered: 'U registru PDV-a', email: 'Kontaktna e-adresa',
  iban: 'IBAN', bic: 'SWIFT/BIC', series: 'Serija računa', firstNumber: 'Prvi broj u novoj godini i seriji',
  threshold: 'Osobni godišnji prag (EUR)', year: 'Godina', trackedTurnover: 'Evidentirani promet',
  thresholdUnset: 'Prag nije postavljen', apply: 'Primijeni',
  ordinary: 'Račun ispunjava uvjete podržanog postupka izdavanja.',
  needsClassification: 'Potvrdite vrstu kupca, porezno sjedište, poslovni nastan primatelja, opće B2B pravilo i tretman PDV-a.',
  consumerUnsupported: 'Računi potrošačima zahtijevaju zaseban F1 postupak. Ovdje nije moguće izdati ovaj nacrt.',
  domesticUnsupported: 'Domaća transakcija je izvan trenutačnog postupka izdavanja. Otvorite Domaći računi i fiskalizacija.',
  unsupportedInvoice: 'Ovaj postupak izdavanja podržava prekogranične B2B usluge prema općem pravilu izvan područja hrvatskog PDV-a.',
  reviewVatTerritory: 'Provjerite poslovni nastan primatelja, stvarno područje primjene PDV-a i odabrani tretman.',
  taxpayerRequired: 'Unesite profil poreznog obveznika u postavkama.',
  staleInvoice: 'Nacrt je promijenjen. Otvorite ga ponovno prije daljnjih izmjena.',
  immutableInvoice: 'Izdani dokumenti su zaključani. Ako je račun prihvatljiv za ispravak, izdajte odobrenje.',
  invalidCsrf: 'Sigurnosni token je obnovljen. Pokušajte ponovno.',
  unexpectedError: 'Radnja nije uspjela. Pokušajte ponovno.',
  invalidRequest: 'Provjerite unesene podatke i pokušajte ponovno.',
  wrongPassword: 'Korisničko ime ili lozinka nisu ispravni.', wrongSetupCode: 'Kod za postavljanje nije točan.',
  alreadySetUp: 'Administrator već postoji. Osvježite stranicu za prijavu.',
  passwordLength: 'Unesite od 14 do 128 znakova.', rateLimited: 'Previše pokušaja. Pokušajte ponovno za minutu.',
  rateRequired: 'Unesite iznos tečaja, datum primjene i dokaz o tečaju.',
  rateDateInvalid: 'Datum primjene tečaja mora biti na dan primitka ili ranije.',
  overpayment: 'Primitak je veći od otvorenog iznosa.',
  duplicateReference: 'Za ovaj račun već postoji primitak s tom bankovnom referencom.',
  legalNoteRequired: 'Unesite poreznu napomenu prije izdavanja.',
  missingBusinessIdentifier: 'Unesite poslovni ili PDV identifikator kupca.',
  supplierVatId: 'Unesite dodijeljeni hrvatski PDV ID u obliku HR i vaš OIB.',
  supplierVatIdRequired: 'U postavkama unesite dodijeljeni hrvatski PDV ID prije izdavanja računa s prijenosom porezne obveze u EU-u.',
  customerEuVatIdRequired: 'Unesite valjani PDV ID poslovnog primatelja u EU-u pod kupcima i provjerite područje primjene PDV-a.',
  invoiceRateRequired: 'Unesite tečaj računa, datum primjene i izvor za protuvrijednost u EUR.',
  invoiceRateInvalid: 'Unesite pozitivan tečaj s najviše osam decimala i valjani datum primjene.',
  invoiceRateDate: 'Datum primjene tečaja mora biti na dan izdavanja računa ili ranije.',
  positiveTotal: 'Ukupan iznos računa mora biti pozitivan.',
  lineAmounts: 'Provjerite količine, cijene i popuste. Najviše četiri decimale za količinu i cijenu te dvije za postotak.',
  lineCount: 'Dodajte između 1 i 100 stavki.',
  receiptAmounts: 'Unesite pozitivan iznos s najviše dvije decimale i tečaj s najviše osam.',
  receivedOnInvalid: 'Odaberite datum primitka od datuma izdavanja do danas.',
  serviceDateInvalid: 'Unesite datum obavljene usluge do datuma izdavanja.',
  invoiceNext: 'Predloženi broj računa',
  invoiceCheck: 'Broj se dodjeljuje pri izdavanju. Provjerite slijed brojeva, kupca, poreznu napomenu, tečaj i podatke za uplatu u PDF-u nacrta.',
  invoiceNumberChanged: 'Sljedeći broj se promijenio. Ponovno učitajte nacrt i provjerite novi broj prije izdavanja.',
  previewEdited: 'Sljedeći broj prema nespremljenim postavkama',
  previewSaved: 'Sljedeći broj prema spremljenim postavkama',
  previewTaken: 'Broj je već zauzet. Provjerite slijed prije izdavanja.',
  previewFailed: 'Pregled nije dostupan. Provjerite broj na nacrtu.',
  previewHelp: 'Za prekogranične B2B račune. Pregled ne rezervira broj. Serija je interna oznaka. Postojeći brojač ima prednost pred početnim brojem.',
  previewImport: 'Uvoz povijesnih računa',
  continueSave: 'Za nastavak bez uvoza najprije spremite postavke.',
  continueTitle: 'Nastavi bez uvoza',
  continueGuide: 'Samo za nekorištenu seriju. Unesite zadnji broj izdan izvan CroLedgera. Time postavljate godišnji brojač bez stvaranja starih računa i primitaka.',
  continueLast: 'Zadnji izdani broj',
  continueConfirm: 'Provjerio sam godinu, seriju i sljedeći broj. Potvrđeni brojač ovdje se ne može poništiti.',
  continueInvalid: 'Upišite broj poput 23-1-1 s rednim brojem manjim od 999999.',
  continuationConflict: 'Nastavak nije moguć. Osvježite postavke i provjerite godinu, postojeće brojeve i seriju.',
  numberLimit: 'Iscrpljen je raspon brojeva za ovu godinu i seriju.',
  invoiceNotFound: 'Račun nije pronađen.', customerNotFound: 'Kupac nije pronađen.',
  creditUnavailable: 'U ovoj verziji može se potpuno odobriti samo neplaćeni izdani račun.',
  fixedTaxpayer: 'Za drugi OIB ili pravni oblik aktivnog poduzetnika koristite zasebnu instalaciju.',
  oibInvalid: 'Unesite valjan hrvatski OIB.', ibanInvalid: 'Unesite valjan hrvatski IBAN.', bicInvalid: 'Unesite hrvatski SWIFT/BIC.',
  thresholdAmount: 'Unesite pozitivan prag s najviše dvije decimale.',
  taxCountryInvalid: 'Unesite valjanu dvoslovnu oznaku države.',
  seriesInvalid: 'Unesite do 12 slova ili znamenki i prvi broj između 1 i 999999.',
  demoProfile: 'Demo koristi unaprijed postavljenog izmišljenog poreznog obveznika.',
};

const errorMessages: Record<string, Message> = {
  rateDate: 'rateDateInvalid', receivedOn: 'receivedOnInvalid', serviceDate: 'serviceDateInvalid',
  oib: 'oibInvalid', iban: 'ibanInvalid', bic: 'bicInvalid', taxCountry: 'taxCountryInvalid',
  billingCountry: 'taxCountryInvalid', series: 'seriesInvalid', bankReference: 'bankReference',
  creditReason: 'creditReason', exclusionReason: 'exclusionReason', name: 'name', address: 'address',
};

@Injectable({ providedIn: 'root' })
export class Locale {
  private readonly document = inject(DOCUMENT);
  readonly language = signal<Language>(
    (localStorage.getItem('croledger-language') ?? localStorage.getItem('crocrap-language')) === 'en' ? 'en' : 'hr',
  );

  constructor() {
    effect(() => { this.document.documentElement.lang = this.language(); });
  }

  set(language: Language): void {
    this.language.set(language);
    localStorage.setItem('croledger-language', language);
  }

  t(key: Message): string { return (this.language() === 'hr' ? hr : en)[key]; }

  error(code: string): string {
    return this.t(errorMessages[code] ?? (Object.hasOwn(en, code) ? code as Message : 'unexpectedError'));
  }

  money(value: string, currency: Currency): string {
    return formatMoney(value, currency, this.language());
  }

  date(value: string | null): string {
    return value ? new Intl.DateTimeFormat(this.language() === 'hr' ? 'hr-HR' : 'en-GB', {
      dateStyle: 'medium', timeZone: 'UTC',
    }).format(new Date(value + 'T00:00:00Z')) : '—';
  }
}

export function formatMoney(value: string, currency: Currency, language: Language): string {
  return new Intl.NumberFormat(language === 'hr' ? 'hr-HR' : 'en-GB', {
    style: 'currency', currency, currencyDisplay: 'code',
  }).format(value as `${number}`);
}
