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
    return <img src={url} alt={name ?? ''} className={`rounded-md object-cover ${className}`} />
  }
  return (
    <div className={`bg-raised rounded-md flex items-center justify-center font-semibold text-accent ${className}`}>
      {(name ?? '?').charAt(0).toUpperCase()}
    </div>
  )
}
