import { readonly, ref } from 'vue';

export type ToastTone = 'success' | 'info' | 'warning';

export interface ToastItem {
  id: number;
  message: string;
  tone: ToastTone;
}

const toasts = ref<ToastItem[]>([]);
let nextToastId = 1;

export function useToast() {
  function dismiss(id: number): void {
    toasts.value = toasts.value.filter((item) => item.id !== id);
  }

  function show(message: string, tone: ToastTone = 'info', durationMs = 2200): number {
    const id = nextToastId++;
    toasts.value = [...toasts.value, { id, message, tone }];
    if (durationMs > 0) {
      setTimeout(() => {
        dismiss(id);
      }, durationMs);
    }
    return id;
  }

  return {
    toasts: readonly(toasts),
    show,
    dismiss,
    success: (message: string) => show(message, 'success'),
    info: (message: string) => show(message, 'info'),
    warning: (message: string) => show(message, 'warning'),
  };
}
