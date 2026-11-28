/// <reference types="vite/client" />
/// <reference path="../../packages/shared/src/utd.d.ts" />

declare module '*.vue' {
  import type { DefineComponent } from 'vue'
  const component: DefineComponent<object, object, unknown>
  export default component
}
