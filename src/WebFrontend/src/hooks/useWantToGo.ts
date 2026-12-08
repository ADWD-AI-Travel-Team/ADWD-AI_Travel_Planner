import { useCallback, useEffect, useState } from 'react'
import { getApiErrorMessage } from '../apis/errors'
import {
  addWantToGo,
  getWantToGo,
  removeWantToGo,
  type PagedList,
  type WantToGoEntry,
} from '../apis/member'

const PAGE_SIZE = 20

const EMPTY_PAGE: PagedList<WantToGoEntry> = {
  items: [],
  pageNumber: 1,
  pageSize: PAGE_SIZE,
  totalCount: 0,
  totalPages: 0,
  hasNextPage: false,
  hasPreviousPage: false,
}

type UseWantToGoResult = {
  page: PagedList<WantToGoEntry>
  isLoading: boolean
  isLoadingMore: boolean
  isAdding: boolean
  pendingPlaceId: string | null
  error: string | null
  refresh: () => Promise<boolean>
  loadMore: () => Promise<void>
  add: (placeId: string) => Promise<boolean>
  remove: (placeId: string) => Promise<boolean>
}

export function useWantToGo(): UseWantToGoResult {
  const [page, setPage] = useState(EMPTY_PAGE)
  const [isLoading, setIsLoading] = useState(true)
  const [isLoadingMore, setIsLoadingMore] = useState(false)
  const [isAdding, setIsAdding] = useState(false)
  const [pendingPlaceId, setPendingPlaceId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const refresh = useCallback(async () => {
    setIsLoading(true)
    setError(null)
    try {
      setPage(await getWantToGo(1, PAGE_SIZE))
      return true
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not load your saved places.'))
      return false
    } finally {
      setIsLoading(false)
    }
  }, [])

  useEffect(() => {
    let active = true
    getWantToGo(1, PAGE_SIZE)
      .then((result) => {
        if (active) setPage(result)
      })
      .catch((requestError: unknown) => {
        if (active) {
          setError(getApiErrorMessage(requestError, 'Could not load your saved places.'))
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
      const nextPage = await getWantToGo(page.pageNumber + 1, page.pageSize)
      setPage((currentPage) => ({
        ...nextPage,
        items: [...currentPage.items, ...nextPage.items],
      }))
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not load more saved places.'))
    } finally {
      setIsLoadingMore(false)
    }
  }, [isLoadingMore, page])

  const add = useCallback(async (placeId: string) => {
    setIsAdding(true)
    setError(null)
    try {
      await addWantToGo(placeId)
      return await refresh()
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not save this place.'))
      return false
    } finally {
      setIsAdding(false)
    }
  }, [refresh])

  const remove = useCallback(async (placeId: string) => {
    setPendingPlaceId(placeId)
    setError(null)
    try {
      await removeWantToGo(placeId)
      setPage((currentPage) => {
        const totalCount = Math.max(0, currentPage.totalCount - 1)
        return {
          ...currentPage,
          items: currentPage.items.filter((place) => place.placeId !== placeId),
          totalCount,
          totalPages: Math.ceil(totalCount / currentPage.pageSize),
          hasNextPage: currentPage.pageNumber * currentPage.pageSize < totalCount,
        }
      })
      return true
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not remove this place.'))
      return false
    } finally {
      setPendingPlaceId(null)
    }
  }, [])

  return {
    page,
    isLoading,
    isLoadingMore,
    isAdding,
    pendingPlaceId,
    error,
    refresh,
    loadMore,
    add,
    remove,
  }
}
