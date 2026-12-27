import { Component, inject, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Locale } from './locale';

@Component({
  selector:'app-entries',
  imports:[FormsModule],
  styles:['div {display:flex;gap:.5rem;margin:.35rem 0} input {min-width:0;flex:1} button {padding:.4rem .8rem;cursor:pointer}'],
  template:`
    @for (item of parts(); track $index; let i=$index) {
      <div>
        <input [attr.name]="name()" [attr.data-field]="name()" maxlength="500" aria-required="true"
          [attr.aria-label]="title()+' '+(i+1)" [ngModelOptions]="{standalone:true}"
          [ngModel]="item" (ngModelChange)="replace(i,$event)">
        @if (parts().length>1) {
          <button type="button" [attr.aria-label]="locale.t('tradeRemove')+' '+(i+1)" (click)="replace(i,null)">−</button>
        }
      </div>
    }
    <button type="button" (click)="add()" [disabled]="!parts().at(-1)?.trim()">+ {{ title() }}</button>
  `
})
export class Entries {
  readonly locale=inject(Locale);
  readonly name=input.required<string>();
  readonly title=input.required<string>();
  readonly value=input<string|null>();
  readonly changed=output<string>();
  parts() {return (this.value()??'').split(' | ');}
  add() { this.changed.emit(this.value()+' | '); }
  replace(i:number,value:string|null) {
    const next=this.parts();
    if (value===null) next.splice(i,1); else next[i]=value;
    this.changed.emit(next.join(' | '));
  }
}
