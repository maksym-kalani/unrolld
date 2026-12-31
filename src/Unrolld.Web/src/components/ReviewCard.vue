<script setup lang="ts">
import type { Review } from '../api/model.ts'
import { t } from '../i18n/index.ts'
import { dateTime, encodeId } from '../state.ts'
import GameName from './GameName.vue'
import UserLink from './UserLink.vue'

defineProps<{ review: Review; showGame?: boolean }>()
</script>

<template>
  <li class="record review-record">
    <header>
      <h3 v-if="showGame">
        <RouterLink :to="`/games/${encodeId(review.gameId)}`"><GameName :name="review.gameName" :logo="review.gameLogoId" /></RouterLink>
      </h3>
      <h3 v-else-if="review.author"><UserLink :user="review.author" /></h3>
      <h3 v-else>{{ t('profileUnavailable') }}</h3>
      <strong class="review-rating"><span aria-hidden="true">★</span> {{ review.rating }} / 5</strong>
    </header>
    <p class="pre-line">{{ review.text }}</p>
    <footer>
      <time :datetime="review.createdAt">{{ dateTime(review.createdAt) }}</time>
      <slot />
    </footer>
  </li>
</template>
