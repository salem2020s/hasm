/**
 * Reference-counted page scroll lock shared by every modal drawer (navigation menu, workspace panel). Each lock returns its own release; the page is unlocked
 * (and the original overflow restored) only when the LAST lock is released, whatever the order, so two drawers can never leave scrolling stuck.
 */
let count = 0;
let saved = "";
export function lockBodyScroll(): () => void {
  if (count === 0) { saved = document.body.style.overflow; document.body.style.overflow = "hidden"; }
  count++;
  let released = false;
  return () => {
    if (released) return;
    released = true;
    count--;
    if (count === 0) document.body.style.overflow = saved;
  };
}
