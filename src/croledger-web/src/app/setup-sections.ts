import { Component, inject, input, model } from '@angular/core';
import { Locale } from './locale';

export type Section = 'business' | 'tax' | 'billing' | 'banks' | 'history';
export interface Step { key:Section; summary:string; missing?:number; locked?:boolean }

export function sectionName(key:Section, hr:boolean) {
  const names = {
    business:['Podaci obrta','Business details'], tax:['Porezni profil','Tax profile'],
    billing:['Izdavanje računa','Invoicing'], banks:['Bankovni računi','Payment accounts'],
    history:['Ranije poslovanje','Prior activity']
  };
  return names[key][hr?0:1];
}

@Component({
  selector:'app-setup-sections',
  template:`
    <nav [attr.aria-label]="hr()?'Cjeline postavljanja':'Setup sections'">
      @for (step of steps(); track step.key; let i=$index) {
        <button type="button" [attr.data-step]="step.key" [disabled]="step.locked"
          [attr.aria-expanded]="selected()===step.key && !collapsed()" [attr.aria-current]="selected()===step.key?'step':null" (click)="select(step.key)">
          <strong>{{i+1}} · {{name(step.key,hr())}}</strong>
          <small>{{ step.summary }}</small>
          @if (step.missing) {
            <b>{{hr()?'Za provjeru':'Review'}} · {{step.missing}}</b>
          } @else if (!step.locked && selected()!==step.key) {
            <span>{{hr()?'Otvori':'Open'}} ›</span>
          }
        </button>
      }
    </nav>
    <div [hidden]="collapsed()" class="body">
      <ng-content />
      <div class="actions">
        @if (neighbour(-1); as prev) {
          <button type="button" class="move" (click)="select(prev.key)">‹ {{ name(prev.key,hr()) }}</button>
        }
        @if (neighbour(1); as next) {
          <button type="button" class="move" (click)="select(next.key)">{{ name(next.key,hr()) }} ›</button>
        }
      </div>
    </div>
  `,
  styles:[`
    :host {display:block;min-width:0;margin:1rem 0;overflow-wrap:anywhere}
    nav {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,9rem),1fr));gap:.6rem;margin-bottom:1.2rem}
    button {text-align:left;background:white;border:1px solid var(--line);border-radius:.7rem;
      padding:.8rem;color:var(--ink);cursor:pointer;min-width:0;overflow-wrap:anywhere}
    nav:empty {display:none}
    nav button {display:flex;flex-direction:column;gap:.32rem}
    button:hover:not(:disabled),button[aria-current] {background:var(--accent-bg);border-color:#006657}
    button:disabled {background:#f2f5f8;cursor:default}
    span,.move {color:#00584e;font-weight:600}
    b {color:#a53615}
    .actions {margin-top:1rem;justify-content:space-between}
    .body[hidden],.actions:empty {display:none}
    @media(max-width:600px){nav {grid-template-columns:1fr 1fr} nav button {padding:.6rem} small {font-size:.8rem}}
  `]
})
export class SetupSections {
  readonly steps=input.required<Step[]>();
  readonly selected=model<Section>('business');
  readonly collapsed=model(false);
  readonly locale=inject(Locale);
  readonly name=sectionName;
  hr(){return this.locale.language()==='hr';}
  neighbour(delta:number) {
    const list=this.steps().filter(s=>!s.locked);
    return list[list.findIndex(s=>s.key===this.selected())+delta];
  }
  select(key:Section){
    this.collapsed.set(this.selected()===key && !this.collapsed());
    this.selected.set(key);
  }
}
