/** Simula a largura da tela para `useLarguraDesktop` (≥ 1024 px = desktop). Desfazer com {@link restaurarLargura}. */
export function simularLargura(desktop: boolean) {
  Object.defineProperty(window, 'matchMedia', {
    configurable: true,
    value: (media: string) => ({ matches: desktop, media, addEventListener: () => undefined, removeEventListener: () => undefined }),
  });
}

export function restaurarLargura() {
  Reflect.deleteProperty(window, 'matchMedia');
}
