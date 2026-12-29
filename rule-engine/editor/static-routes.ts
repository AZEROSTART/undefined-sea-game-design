/**
 * 静态资源白名单：editor/server.ts 只按精确路径开放试玩所需的页面、模块、
 * 本地化的 three.js/GLTFLoader 与 sixth.glb/nodes.json；不做目录浏览或通配静态服务。
 */
export interface StaticRoute {
  /** 相对 editor/public 的固定文件路径。 */
  file: string;
  contentType: string;
}

export const STATIC_ROUTES: Readonly<Record<string, StaticRoute>> = Object.freeze({
  '/': { file: 'index.html', contentType: 'text/html; charset=utf-8' },
  '/index.html': { file: 'index.html', contentType: 'text/html; charset=utf-8' },
  '/styles.css': { file: 'styles.css', contentType: 'text/css; charset=utf-8' },
  '/app.js': { file: 'app.js', contentType: 'text/javascript; charset=utf-8' },
  '/three3d.js': { file: 'three3d.js', contentType: 'text/javascript; charset=utf-8' },
  '/three3d-core.js': { file: 'three3d-core.js', contentType: 'text/javascript; charset=utf-8' },
  '/vendor/three.module.js': { file: 'vendor/three.module.js', contentType: 'text/javascript; charset=utf-8' },
  '/vendor/three.core.js': { file: 'vendor/three.core.js', contentType: 'text/javascript; charset=utf-8' },
  '/vendor/loaders/GLTFLoader.js': { file: 'vendor/loaders/GLTFLoader.js', contentType: 'text/javascript; charset=utf-8' },
  '/vendor/utils/BufferGeometryUtils.js': { file: 'vendor/utils/BufferGeometryUtils.js', contentType: 'text/javascript; charset=utf-8' },
  '/vendor/utils/SkeletonUtils.js': { file: 'vendor/utils/SkeletonUtils.js', contentType: 'text/javascript; charset=utf-8' },
  '/vendor/LICENSE-three.txt': { file: 'vendor/LICENSE-three.txt', contentType: 'text/plain; charset=utf-8' },
  '/runtime/sixth.glb': { file: 'runtime/sixth.glb', contentType: 'model/gltf-binary' },
  '/runtime/nodes.json': { file: 'runtime/nodes.json', contentType: 'application/json; charset=utf-8' },
});

export const STATIC_SECURITY_HEADERS: Readonly<Record<string, string>> = Object.freeze({
  'X-Content-Type-Options': 'nosniff',
  'Referrer-Policy': 'no-referrer',
  'Cross-Origin-Resource-Policy': 'same-origin',
});

export function resolveStaticRoute(pathname: string): StaticRoute | null {
  return Object.prototype.hasOwnProperty.call(STATIC_ROUTES, pathname) ? STATIC_ROUTES[pathname] : null;
}
