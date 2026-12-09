using UnityEngine;
using UnityEngine.Tilemaps;
namespace TrickOrRage {
	public class FakeBlockScript : MonoBehaviour
	{
		public GameObject text;
		[SerializeField] private Color revealedColor = Color.red;
		
		private Tilemap tilemap;

		private void Awake()
		{
			if (text != null)
			{
				text.SetActive(false);
			}
			tilemap = GetComponent<Tilemap>();
		}
		private void OnTriggerEnter2D(Collider2D other) {
			if (text != null)
			{
				text.SetActive(true);
			}
			if (other.TryGetComponent(out PlayerController player))
			{
				tilemap.color = revealedColor;
			}
		}
	}
}

