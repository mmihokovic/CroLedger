export function validOwner(value:string) {
  if (!/^[0-9]{11}$/.test(value) || value === '00000000000') return false;
  let remainder = 10;
  for (const digit of value.slice(0,10)) {
    remainder = (((remainder + Number(digit)) % 10 || 10) * 2) % 11;
  }
  return (11 - remainder) % 10 === Number(value[10]);
}
