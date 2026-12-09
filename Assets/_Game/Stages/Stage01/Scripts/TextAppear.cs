using System;
using TMPro;
using UnityEngine;

public class TextAppear : MonoBehaviour
{
	public GameObject text;
	private void Awake()
	{
		if (text != null)
		{
			text.SetActive(false);
		}
	}
	private void OnCollisionEnter2D(Collision2D collision)
	{
		if (text != null)
		{
			text.SetActive(true);
		}
	}
}
