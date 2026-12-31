import { createRouter, createWebHistory } from 'vue-router'
import type { RouteLocationNormalized } from 'vue-router'
import { keepReturn, landing, staff, viewer } from './session.ts'

const auth = () => import('./views/AuthPage.vue')
const campaigns = () => import('./views/CampaignPage.vue')
const catalog = () => import('./views/CatalogPage.vue')
const game = () => import('./views/GamePage.vue')
const profile = () => import('./views/ProfilePage.vue')
const social = () => import('./views/SocialPage.vue')
const manage = () => import('./views/StaffPage.vue')

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', redirect: () => viewer.value ? landing() : '/login' },
    ...['/login','/register','/password/forgot','/password/reset'].map(path => ({ path, component: auth, meta: { public: true } })),
    { path: '/campaigns', component: () => import('./views/CampaignsPage.vue') },
    { path: '/campaigns/:id(\\d+)', redirect: to => ({ path: `/campaigns/${to.params.id}/sessions`, query: to.query }) },
    { path: '/campaigns/:id(\\d+)/:section(sessions|members|characters|history|about|manage)/:item(\\d+)?', component: campaigns },
    { path: '/catalog', component: catalog },
    { path: '/games/:id(\\d+)', component: game },
    { path: '/games/:id(\\d+)/reviews/:review(\\d+)', component: game },
    { path: '/users', component: () => import('./views/UsersPage.vue') },
    { path: '/users/:id(\\d+)/:section(statistics|reviews|favorites|wishlist)?', component: profile },
    { path: '/account', name: 'account', component: profile },
    { path: '/recaps/:year(\\d+)', component: () => import('./views/RecapPage.vue') },
    ...['/feed','/notifications'].map(path => ({ path, component: social })),
    { path: '/invitations', redirect: '/notifications' },
    { path: '/staff', redirect: '/staff/users' },
    { path: '/staff/users/:id(\\d+)?', component: manage, meta: { staff: true } },
    { path: '/staff/bans', component: manage, meta: { staff: true } },
    { path: '/staff/catalog', component: catalog, meta: { staff: true } },
    { path: '/staff/catalog/:id(\\d+)/:section(reviews)?', component: game, meta: { staff: true } },
    { path: '/:pathMatch(.*)*', component: () => import('./views/NotFoundPage.vue'), meta: { notFound: true } },
  ],
  scrollBehavior(to, from, saved) { return saved ?? (to.path !== from.path ? { top: 0 } : false) },
})

const safeQuery = new Set(['recapPage','name','status','page','tags','state','sortBy','sortDirection','search','id','role','isBanned','isDeleted','activeOnly','bannedByUserId','userId','filter','invitationPage','relation','authorId','sessionPage','sessionStatus','pastPage','gameId'])
function safeFrom(value: unknown) {
  if (typeof value !== 'string' || value.length > 2048 || !value.startsWith('/') || value.startsWith('//') || /[\\#\u0000-\u001f]/.test(value)) return undefined
  const origin = router.resolve(value)
  if (!/^\/(campaigns|catalog|users(?:\/[1-9]\d{0,18}\/(?:favorites|wishlist))?|staff\/catalog|staff\/users(?:\/[1-9]\d{0,18})?)$/.test(origin.path)) return undefined
  return router.resolve({ path: origin.path, query: Object.fromEntries(Object.entries(origin.query).filter(([key]) => safeQuery.has(key))) }).fullPath
}
export function rememberPage(to: RouteLocationNormalized) {
  if (to.meta.notFound || to.meta.public) return
  const query = Object.fromEntries(Object.entries(to.query).filter(([key]) => safeQuery.has(key)))
  const from = safeFrom(to.query.from)
  const source = /^\/recaps\/\d+$/.test(to.path) && to.query.source === 'notifications' ? 'notifications' : undefined
  keepReturn(router.resolve({ path: to.path, query: { ...query, from, source } }).fullPath)
}

router.beforeEach(to => {
  if (to.meta.public) {
    if (Object.keys(to.query).length || to.hash) return { path: to.path, replace: true }
    if (viewer.value) return { path: landing(), replace: true }
    return
  }
  if (!viewer.value) {
    rememberPage(to)
    return { path: '/login', replace: true }
  }
  if (to.name === 'account') return { path: `/users/${viewer.value.id}`, query: to.query, hash: to.hash, replace: true }
  if (to.meta.staff && !staff()) return { path: landing(), replace: true }
})

export function allowedReturn(path: string) {
  if (!path.startsWith('/') || /^\/[/\\]/.test(path) || /[\\\u0000-\u001f]/.test(path)) return false
  const target = router.resolve(path)
  return !!target.matched.length && !target.meta.public && !target.meta.notFound && (!target.meta.staff || staff())
}
