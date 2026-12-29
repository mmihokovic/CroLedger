import { Component, inject, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Locale } from './locale';

@Component({
  selector:'app-entries',
  imports:[FormsModule],
  styles:['.entry {display:block;width:100%;text-align:left;overflow-wrap:anywhere;border:1px solid var(--line);border-radius:.5rem;background:#f4f8fc;margin:.4rem 0} [hidden]{display:none} div {display:flex;gap:.5rem;margin:.35rem 0} input {min-width:0;flex:1} button {padding:.4rem .8rem;cursor:pointer}'],
  template:`
    @for (item of parts(); track $index; let i=$index) {
      @if (parts().length>1 && i!==selected) {
        <button type="button" class="entry" (click)="selected=i">{{i+1}} · {{item || title()}} ✎</button>
      }
      <div [hidden]="parts().length>1 && i!==selected">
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
  selected=0;
  add() { this.selected=this.parts().length; this.changed.emit(this.value()+' | '); }
  replace(i:number,value:string|null) {
    const next=this.parts();
    if (value===null) {next.splice(i,1);this.selected=0;} else next[i]=value;
    this.changed.emit(next.join(' | '));
  }
}
