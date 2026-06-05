import { useAvatar } from '../hooks/useAvatar'

// Photo if the user has one, letter circle otherwise. Size via className
// (e.g. "w-10 h-10"); shape/colors match the old letter circles.
export function Avatar({ userId, name, className = '' }: {
  userId?: string | null
  name?: string | null
  className?: string
}) {
  const url = useAvatar(userId)
  if (url) {
    return <img src={url} alt={name ?? ''} className={`rounded-2xl object-cover ${className}`} />
  }
  return (
    <div className={`bg-blue-50 dark:bg-blue-950 rounded-2xl flex items-center justify-center font-semibold text-blue-600 dark:text-blue-400 ${className}`}>
      {(name ?? '?').charAt(0).toUpperCase()}
    </div>
  )
}
