import { Component, inject, input } from '@angular/core';
import { Locale } from './locale';

const topics:Record<string,[string,string]> = {
  oib:['OIB vlasnika ima 11 znamenki. Provjeri ga u izvatku. MBO označava obrt, a isti vlasnik može imati više obrta.',
    'Use the 11-digit owner OIB from the extract. MBO identifies the trade. One owner can have several trades.'],
  mbo:['Matični broj obrta prepiši iz Obrtnog registra. Služi za razlikovanje obrta istog vlasnika.',
    'Copy the trade registration number from the Trade Register to distinguish trades of the same owner.'],
  vatId:['Unesi PDV ID samo ako ga je Porezna uprava dodijelila. Provjeri zasebno upis u registar PDV-a.',
    'Enter a VAT ID only if assigned by the Tax Administration. Check domestic VAT registration separately.'],
  vat:['Provjeri status u registru PDV-a za odabrano razdoblje. Za izdavanje se provjerava profil na datum računa.',
    'Check domestic VAT registration for this period. Invoices use the profile effective on their issue date.'],
  from:['Upiši prvi dan primjene prema RPO-u ili rješenju. Oba datuma ulaze u razdoblje. Ako se status nastavlja, odaberi „Vrijedi do promjene”.',
    'Use the first effective day from the taxpayer register or decision. Both dates are inclusive. Select No end date if still current.'],
  to:['Zaključi prethodno razdoblje prije dodavanja novoga. Primjerice, ako promjena vrijedi od 1. srpnja, prethodno završava 30. lipnja.',
    'End the previous period before adding another. For a change on 1 July, the previous period ends on 30 June.'],
  insurance:['Ako ti je obrt jedino zaposlenje, provjeri osiguranje preko obrta. Ako radiš i kod poslodavca, provjeri drugu osnovu. Odabir utječe na obračun doprinosa.',
    'Check your insurance record. If the trade is your only work, check coverage through it. Employment may provide another basis. This affects contributions.'],
  evidence:['Kratko navedi izvor i datum, npr. rješenje ili izvadak iz RPO-a. Služi za kasniju provjeru promjene. Ne lijepi cijeli dokument.',
    'Record a short reference and date, such as a decision or register extract, for later review. Omit the document contents.'],
  series:['Interna oznaka brojača prema pravilima numeracije, primjerice INV. Za nastavak 23-1-1 koristi zasebnu potvrdu posljednjeg broja.',
    'Internal counter code from your numbering rules, for example INV. Continue 23-1-1 by confirming the last number separately.'],
  firstNumber:['Početak nove serije ili godine. Postojeći brojač ima prednost. Pregled ništa ne rezervira.',
    'Start of a new series or year. An existing counter takes precedence. Preview reserves nothing.'],
  previous:['Prepiši zadnji izdani broj iz svoje evidencije. Za 23-1-1 potvrdi prijedlog 24-1-1 samo jednom. To mijenja brojač bez uvoza starih računa.',
    'Copy the last number issued externally. For 23-1-1 confirm 24-1-1 once. This updates the counter without importing invoices.'],
  terms:['Zadano je 30 dana. Na nacrtu možeš promijeniti predloženi datum dospijeća. Naplatu evidentiraj tek kad novac stigne.',
    'Defaults to 30 days. Change the proposed due date on the draft. Record payment separately when received.'],
  currency:['Potvrdi valutu s kupcem i provjeri da za tu valutu imaš upute banke. GBP račun ne daje upute za EUR.',
    'Agree the currency with the customer and verify matching payment instructions. GBP details do not establish an EUR route.'],
  primary:['Odaberi jedan aktivan zadani račun po valuti. Drugu banku odaberi kod kupca ili na nacrtu računa.',
    'Choose one active default per currency. Override it for a customer or on an invoice draft.'],
  route:['Prepiši upute banke za odabranu valutu. Za lokalni GBP trebaju sort code i britanski broj računa. Za SWIFT provjeri IBAN i BIC. Odaberi oba puta samo ako ih banka potvrđuje.',
    'Follow bank instructions for this currency. Local GBP needs a sort code and UK account number. Check IBAN and BIC for SWIFT. Choose both only if confirmed.'],
  sortCode:['Prepiši šest znamenki i osmeroznamenkasti broj računa iz lokalnih GBP uputa. Sačuvaj početne nule.',
    'Copy the six-digit sort code and eight-digit account number from local GBP instructions. Preserve leading zeros.'],
  bic:['BIC označava banku. Koristi BIC uz odgovarajući IBAN iz međunarodnih uputa. Posrednička banka ima zasebno polje.',
    'BIC identifies the bank. Use the BIC paired with the IBAN in international instructions. The intermediary bank has its own field.']
};
@Component({
  selector:'app-setup-help',
  template:`
    @if (topics[field()]; as info) {
      <details [attr.data-help]="field()">
        <summary>{{ hr()?'Kako ispuniti?':'How to fill this in' }}</summary>
        <p>{{info[hr()?0:1]}}</p>
      </details>
    }
  `,
  styles:[`
    :host {display:block}
    details {font-size:.875rem;line-height:1.45;margin:.35rem 0;color:var(--muted)}
    summary {cursor:pointer;color:#00584e;font-weight:600;padding:.24rem 0}
    p {background:#f1f6fa;padding:.65rem;border-radius:.5rem}
  `]
})
export class SetupHelp {
  readonly field=input.required<string>();
  readonly locale=inject(Locale);
  readonly topics=topics;
  hr(){return this.locale.language()==='hr';}
}
