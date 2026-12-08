import { useCallback, useEffect, useState } from 'react'
import { getApiErrorMessage } from '../apis/errors'
import {
  getVisitedPlaces,
  savePlaceReview,
  type PagedList,
  type VisitedPlace,
} from '../apis/member'

const PAGE_SIZE = 20

const EMPTY_PAGE: PagedList<VisitedPlace> = {
  items: [],
  pageNumber: 1,
  pageSize: PAGE_SIZE,
  totalCount: 0,
  totalPages: 0,
  hasNextPage: false,
  hasPreviousPage: false,
}

type UseVisitedPlacesResult = {
  page: PagedList<VisitedPlace>
  isLoading: boolean
  isLoadingMore: boolean
  pendingReviewPlaceId: string | null
  error: string | null
  refresh: () => Promise<boolean>
  loadMore: () => Promise<void>
  saveReview: (placeId: string, rating: number) => Promise<boolean>
}

export function useVisitedPlaces(): UseVisitedPlacesResult {
  const [page, setPage] = useState(EMPTY_PAGE)
  const [isLoading, setIsLoading] = useState(true)
  const [isLoadingMore, setIsLoadingMore] = useState(false)
  const [pendingReviewPlaceId, setPendingReviewPlaceId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const refresh = useCallback(async () => {
    setIsLoading(true)
    setError(null)
    try {
      setPage(await getVisitedPlaces(1, PAGE_SIZE))
      return true
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not load your visited places.'))
      return false
    } finally {
      setIsLoading(false)
    }
  }, [])

  useEffect(() => {
    let active = true
    getVisitedPlaces(1, PAGE_SIZE)
      .then((result) => {
        if (active) setPage(result)
      })
      .catch((requestError: unknown) => {
        if (active) {
          setError(getApiErrorMessage(requestError, 'Could not load your visited places.'))
        }
      })
      .finally(() => {
        if (active) setIsLoading(false)
      })

    return () => {
      active = false
    }
  }, [])

  const loadMore = useCallback(async () => {
    if (!page.hasNextPage || isLoadingMore) return

    setIsLoadingMore(true)
    setError(null)
    try {
      const nextPage = await getVisitedPlaces(page.pageNumber + 1, page.pageSize)
      setPage((currentPage) => ({
        ...nextPage,
        items: [...currentPage.items, ...nextPage.items],
      }))
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not load more visited places.'))
    } finally {
      setIsLoadingMore(false)
    }
  }, [isLoadingMore, page])

  const saveReview = useCallback(async (placeId: string, rating: number) => {
    setPendingReviewPlaceId(placeId)
    setError(null)
    try {
      const review = await savePlaceReview(placeId, rating)
      setPage((currentPage) => ({
        ...currentPage,
        items: currentPage.items.map((place) => (
          place.placeId === placeId ? { ...place, review } : place
        )),
      }))
      return true
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not save this rating.'))
      return false
    } finally {
      setPendingReviewPlaceId(null)
    }
  }, [])

  return {
    page,
    isLoading,
    isLoadingMore,
    pendingReviewPlaceId,
    error,
    refresh,
    loadMore,
    saveReview,
  }
}
