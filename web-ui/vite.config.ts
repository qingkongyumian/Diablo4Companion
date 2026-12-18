import { fileURLToPath, URL } from 'node:url';
import { defineConfig } from 'vitest/config';
import vue from '@vitejs/plugin-vue';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
  base: './',
  plugins: [vue(), tailwindcss()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    port: 5173,
    strictPort: true,
  },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    sourcemap: false,
    rollupOptions: {
      output: {
        // Load Reka's async tooltip implementations with their triggers so the
        // first equipment hover doesn't have to fetch two more scripts.
        manualChunks(id) {
          if (id.includes('/reka-ui/dist/Tooltip')) return 'tooltips';
          if (id.includes('/node_modules/reka-ui/') || id.includes('/node_modules/@internationalized/')) {
            return 'reka-ui';
          }
          if (id.includes('/node_modules/lucide-vue-next/')) return 'lucide';
          if (
            id.includes('/node_modules/vue/') ||
            id.includes('/node_modules/@vue/') ||
            id.includes('/node_modules/vue-router/') ||
            id.includes('/node_modules/pinia/')
          ) {
            return 'vue-vendor';
          }
        },
      },
    },
  },
  test: {
    environment: 'happy-dom',
    include: ['tests/**/*.spec.ts'],
  },
});
